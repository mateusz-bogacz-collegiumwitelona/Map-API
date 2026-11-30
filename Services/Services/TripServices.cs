using Domain.Common;
using Domain.Const;
using Domain.Exceptions;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using NetTopologySuite.Simplify;
using Services.Accessors.Interfaces;
using Services.Command.List;
using Services.Helpers;
using Services.Interfaces;
using Services.QueryExtension;
using Services.Response.Trip;

namespace Services.Services
{
    public class TripServices : ITripServices
    {
        private readonly AppDbContext _context;
        private readonly ILogger<TripServices> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;

        private CancellationToken _ct => _ctAccessor.Token;

        public TripServices(
            AppDbContext context,
            ILogger<TripServices> logger,
            ICancellationTokenAccessor ctAccessor)
        {
            _context = context;
            _logger = logger;
            _ctAccessor = ctAccessor;
        }

        public async Task<Result<List<TripRouteResponse>>> GetTripRoutesAsync(Guid currentUserId, Guid? targetUserId = null, int? year = null)
        {
            var resolvedUserId = await EnsureCanReadAsync(currentUserId, targetUserId);

            var trips = await _context.Trips
                .AsNoTracking()
                .Where(t => t.UserId == resolvedUserId && (year == null || t.StartDate.Year == year))
                .OrderByDescending(t => t.StartDate)
                .ThenBy(t => t.Id)
                .Select(t => new TripRouteResponse
                {
                    TripId = t.Id,
                    Title = t.Title,
                    StartDate = t.StartDate,
                    EndDate = t.EndDate,
                    Segments = _context.TripSegments
                        .Where(s => s.TripId == t.Id)
                        .OrderBy(s => s.OrderIndex)
                        .Select(s => new TripRouteSegmentResponse
                        {
                            OrderIndex = s.OrderIndex,
                            TransportType = s.TransportType,
                            DistanceKm = s.DistanceKm,
                            IsFallbackRoute = s.IsFallbackRoute,
                            OriginName = s.OriginPlace.Name,
                            DestinationName = s.DestinationPlace.Name,
                            Coordinates = ToCoordinates(s.Geometry)
                        })
                        .ToList()
                })
                .ToListAsync(_ct);

            _logger.LogInformation("Retrieved {Count} trip routes for user ID: {UserId}, Year: {Year}", trips.Count, resolvedUserId, year);

            return Result<List<TripRouteResponse>>.Success(
                message: "Trip routes retrieved successfully.",
                data: trips,
                statusCode: StatusCodes.Status200OK);
        }

        public async Task<Result<List<VisitedCountryResponse>>> GetVisitedCountriesAsync(Guid currentUserId, Guid? targetUserId = null, int? year = null)
        {
            var resolvedUserId = await EnsureCanReadAsync(currentUserId, targetUserId);

            var segments = _context.TripSegments
                .AsNoTracking()
                .Where(s => s.Trip.UserId == resolvedUserId);

            if (year.HasValue)
            {
                var from = new DateTime(year.Value, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                var to = from.AddYears(1);
                segments = segments.Where(s => s.Trip.StartDate >= from && s.Trip.StartDate < to);
            }

            var places = await segments
                .Select(s => new
                {
                    s.TripId,
                    TripTitle = s.Trip.Title,
                    s.Trip.StartDate,
                    CountryId = s.OriginPlace.CountryId,
                    CountryCode = s.OriginPlace.Country.Code,
                    CountryName = s.OriginPlace.Country.Name,
                    PlaceName = s.OriginPlace.Name
                })
                .Union(segments.Select(s => new
                {
                    s.TripId,
                    TripTitle = s.Trip.Title,
                    s.Trip.StartDate,
                    CountryId = s.DestinationPlace.CountryId,
                    CountryCode = s.DestinationPlace.Country.Code,
                    CountryName = s.DestinationPlace.Country.Name,
                    PlaceName = s.DestinationPlace.Name
                }))
                .ToListAsync(_ct);

            var countries = places
                .GroupBy(p => new { p.CountryId, p.CountryCode, p.CountryName })
                .OrderBy(g => g.Key.CountryName)
                .Select(g => new VisitedCountryResponse
                {
                    CountryCode = g.Key.CountryCode,
                    CountryName = g.Key.CountryName,
                    PlaceNames = g.Select(p => p.PlaceName).Distinct().Order().ToList(),
                    Trips = g
                        .Select(p => new VisitedCountryTripResponse
                        {
                            TripId = p.TripId,
                            Title = p.TripTitle,
                            StartDate = p.StartDate
                        })
                        .DistinctBy(t => t.TripId)
                        .OrderByDescending(t => t.StartDate)
                        .ThenBy(t => t.TripId)
                        .ToList()
                })
                .ToList();

            _logger.LogInformation("Retrieved {Count} visited countries for user ID: {UserId}, Year: {Year}", countries.Count, resolvedUserId, year);

            return Result<List<VisitedCountryResponse>>.Success(
                message: "Visited countries retrieved successfully.",
                data: countries,
                statusCode: StatusCodes.Status200OK);
        }

        public async Task<Result<PagedResult<TripSummaryResponse>>> GetUserTripsAsync(
          BasicListCommand command,
          Guid userId,
          CancellationToken ct = default)
        {
            var token = _ctAccessor.ResolveCancellationToken(ct);
            token.ThrowIfCancellationRequested();

            return await _context.Trips
                .AsNoTracking()
                .Where(t => t.UserId == userId)
                .ApplySearch(command.SearchTerm)
                .ApplySorting(command.SortBy, command.SortDescending)
                .Select(t => new TripSummaryResponse
                {
                    Id = t.Id,
                    Title = t.Title,
                    Description = t.Description == null
                        ? null
                        : t.Description.Length > 100
                            ? t.Description.Substring(0, 100) + "..."
                            : t.Description,
                    StartDate = t.StartDate,
                    EndDate = t.EndDate,
                    TotalDistance = _context.TripSegments
                        .Where(s => s.TripId == t.Id)
                        .Sum(s => (decimal?)s.DistanceKm) ?? 0m,
                    TransportTypes = _context.TripSegments
                        .Where(s => s.TripId == t.Id)
                        .Select(s => s.TransportType)
                        .Distinct()
                        .ToList()
                })
                .ToPagedResultAsync(command.PageNumber, command.PageSize, _logger, "Trips", token);
        }

        private async Task<Guid> EnsureCanReadAsync(Guid currentUserId, Guid? targetUserId)
        {
            var resolvedUserId = targetUserId ?? currentUserId;
            var isOwner = resolvedUserId == currentUserId;

            var canRead = await _context.Users
                .AnyAsync(u => u.Id == resolvedUserId && (isOwner || u.IsPublic), _ct);

            if (!canRead)
            {
                throw new NotFoundException($"User with ID '{resolvedUserId}' was not found.");
            }

            return resolvedUserId;
        }

        private static List<GeoCoordinate> ToCoordinates(Geometry geometry)
            => DouglasPeuckerSimplifier.Simplify(geometry, GeoConst.RouteSimplificationToleranceDegrees)
                .Coordinates
                .Select(c => new GeoCoordinate { Latitude = c.Y, Longitude = c.X })
                .ToList();
    }
}
