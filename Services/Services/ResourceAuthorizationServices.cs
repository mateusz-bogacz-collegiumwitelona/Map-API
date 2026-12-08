using Domain.Common;
using Domain.Const;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Services.Interfaces;

namespace Services.Services
{
    public class ResourceAuthorizationServices : IResourceAuthorizationServices
    {
        private readonly AppDbContext _context;

        public ResourceAuthorizationServices(AppDbContext context)
        {
            _context = context;
        }

        public async Task<Result<Guid>> EnsureCanReadProfileAsync(
            Guid currentUserId,
            Guid? targetUserId = null,
            CancellationToken ct = default)
        {
            var resolvedUserId = targetUserId ?? currentUserId;
            var isOwner = resolvedUserId == currentUserId;

            var canRead = await _context.Users
                .AsNoTracking()
                .AnyAsync(
                    user => user.Id == resolvedUserId && (isOwner || user.IsPublic),
                    ct);

            if (!canRead)
            {
                return Result<Guid>.Failure(
                    message: "User was not found.",
                    errorCode: ErrorCodes.NotFound,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return Result<Guid>.Success(
                message: "Profile access granted.",
                statusCode: StatusCodes.Status200OK,
                data: resolvedUserId);
        }

        public async Task<Result> EnsureCanModifyTripAsync(
            Guid currentUserId,
            Guid tripId,
            CancellationToken ct = default)
        {
            var ownerId = await _context.Trips
                .AsNoTracking()
                .Where(trip => trip.Id == tripId)
                .Select(trip => (Guid?)trip.UserId)
                .FirstOrDefaultAsync(ct);

            if (ownerId is null)
            {
                return Result.Failure(
                    message: $"Trip with ID '{tripId}' was not found.",
                    errorCode: ErrorCodes.NotFound,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return EnsureOwnership(currentUserId, ownerId.Value, "Trip", tripId);
        }

        public async Task<Result> EnsureCanModifyTripSegmentAsync(
            Guid currentUserId,
            Guid segmentId,
            CancellationToken ct = default)
        {
            var ownerId = await _context.TripSegments
                .AsNoTracking()
                .Where(segment => segment.Id == segmentId)
                .Select(segment => (Guid?)segment.Trip.UserId)
                .FirstOrDefaultAsync(ct);

            if (ownerId is null)
            {
                return Result.Failure(
                    message: $"Trip segment with ID '{segmentId}' was not found.",
                    errorCode: ErrorCodes.NotFound,
                    statusCode: StatusCodes.Status404NotFound);
            }

            return EnsureOwnership(currentUserId, ownerId.Value, "Trip segment", segmentId);
        }

        private static Result EnsureOwnership(
            Guid currentUserId,
            Guid resourceOwnerId,
            string resourceName,
            Guid resourceId)
        {
            if (currentUserId != resourceOwnerId)
            {
                return Result.Failure(
                    message: $"{resourceName} with ID '{resourceId}' belongs to another user.",
                    errorCode: ErrorCodes.AccessDenied,
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return Result.Success(
                message: $"{resourceName} access granted.",
                statusCode: StatusCodes.Status200OK);
        }
    }
}
