using Domain.Common;
using Domain.Enum;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Services.Accessors.Interfaces;
using Services.Helpers;
using Services.Helpers.Models;
using Services.Interfaces;
using Services.Mappings;
using Services.QueryExtension;
using Services.Response.Analytics;

namespace Services.Services
{
    public class AnalyticsServices : IAnalyticsServices
    {
        private readonly AppDbContext _context;
        private readonly ILogger<AnalyticsServices> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;
        private readonly IResourceAuthorizationServices _authorization;

        private CancellationToken _ct => _ctAccessor.Token;

        public AnalyticsServices(
            AppDbContext context,
            ILogger<AnalyticsServices> logger,
            ICancellationTokenAccessor ctAccessor,
            IResourceAuthorizationServices authorization)
        {
            _context = context;
            _logger = logger;
            _ctAccessor = ctAccessor;
            _authorization = authorization;
        }

        public async Task<Result<TravelAnalyticsResponse>> GetTravelAnalyticsAsync(
            Guid currentUserId,
            Guid? targetUserId = null,
            int? year = null)
        {
            var authorization = await _authorization.EnsureCanReadProfileAsync(currentUserId, targetUserId, _ct);

            if (!authorization.IsSuccess)
            {
                return authorization.ToFailure<TravelAnalyticsResponse>();
            }

            var readableUserId = authorization.Data;

            var trips = _context.Trips
                .AsNoTracking()
                .Where(trip => trip.UserId == readableUserId)
                .ApplyYearFilter(year);

            var segments = _context.TripSegments
                .AsNoTracking()
                .Where(segment => segment.Trip.UserId == readableUserId)
                .ApplyYearFilter(year);

            var now = DateTime.UtcNow;

            var summary = await _context.Users
                .AsNoTracking()
                .Where(user => user.Id == readableUserId)
                .Select(_ => new TravelAnalyticsSummary
                {
                    CompletedTrips = trips.Count(trip => trip.EndDate != null && trip.EndDate <= now),
                    TotalDistanceKm = segments.Sum(segment => (decimal?)segment.DistanceKm) ?? 0m,
                    CarKm = segments
                        .Where(segment => segment.TransportType == TransportTypeEnum.Car)
                        .Sum(segment => (decimal?)segment.DistanceKm) ?? 0m,
                    PlaneKm = segments
                        .Where(segment => segment.TransportType == TransportTypeEnum.Plane)
                        .Sum(segment => (decimal?)segment.DistanceKm) ?? 0m,
                    TrainKm = segments
                        .Where(segment => segment.TransportType == TransportTypeEnum.Train)
                        .Sum(segment => (decimal?)segment.DistanceKm) ?? 0m,
                    OtherKm = segments
                        .Where(segment => segment.TransportType == TransportTypeEnum.Other)
                        .Sum(segment => (decimal?)segment.DistanceKm) ?? 0m
                })
                .SingleAsync(_ct);

            var originPlaces = segments.Select(segment => new VisitedPlaceProjection
            {
                PlaceId = segment.OriginPlaceId,
                Name = segment.OriginPlace.Name,
                CountryCode = segment.OriginPlace.Country.Code,
                Latitude = segment.OriginPlace.Location.Y,
                Longitude = segment.OriginPlace.Location.X
            });

            var destinationPlaces = segments.Select(segment => new VisitedPlaceProjection
            {
                PlaceId = segment.DestinationPlaceId,
                Name = segment.DestinationPlace.Name,
                CountryCode = segment.DestinationPlace.Country.Code,
                Latitude = segment.DestinationPlace.Location.Y,
                Longitude = segment.DestinationPlace.Location.X
            });

            var uniquePlaces = await originPlaces
                .Union(destinationPlaces)
                .OrderBy(place => place.Name)
                .ThenBy(place => place.PlaceId)
                .ToListAsync(_ct);

            var originCountries = segments.Select(segment => segment.OriginPlace.Country.Code);
            var destinationCountries = segments.Select(segment => segment.DestinationPlace.Country.Code);

            var countryCodes = await originCountries
                .Union(destinationCountries)
                .OrderBy(code => code)
                .ToListAsync(_ct);

            var response = summary.ToResponse(uniquePlaces, countryCodes);

            _logger.LogInformation(
                "Retrieved travel analytics for user ID: {UserId}, Year: {Year}",
                readableUserId,
                year);

            return Result<TravelAnalyticsResponse>.Success(
                message: "Travel analytics retrieved successfully.",
                statusCode: StatusCodes.Status200OK,
                data: response);
        }
    }
}
