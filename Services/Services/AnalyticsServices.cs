using Domain.Common;
using Domain.Enum;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Services.Accessors.Interfaces;
using Services.Helpers;
using Services.Interfaces;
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

            var trips = ApplyYearFilter(
                _context.Trips
                    .AsNoTracking()
                    .Where(t => t.UserId == readableUserId),
                year);

            var segments = ApplyYearFilter(
                _context.TripSegments
                    .AsNoTracking()
                    .Where(s => s.Trip.UserId == readableUserId),
                year);

            var now = DateTime.UtcNow;

            var summary = await _context.Users
                .AsNoTracking()
                .Where(u => u.Id == readableUserId)
                .Select(_ => new
                {
                    CompletedTrips = trips.Count(t => t.EndDate != null && t.EndDate <= now),
                    TotalDistanceKm = segments.Sum(s => (decimal?)s.DistanceKm) ?? 0m,
                    CarKm = segments
                        .Where(s => s.TransportType == TransportTypeEnum.Car)
                        .Sum(s => (decimal?)s.DistanceKm) ?? 0m,
                    PlaneKm = segments
                        .Where(s => s.TransportType == TransportTypeEnum.Plane)
                        .Sum(s => (decimal?)s.DistanceKm) ?? 0m,
                    TrainKm = segments
                        .Where(s => s.TransportType == TransportTypeEnum.Train)
                        .Sum(s => (decimal?)s.DistanceKm) ?? 0m,
                    OtherKm = segments
                        .Where(s => s.TransportType == TransportTypeEnum.Other)
                        .Sum(s => (decimal?)s.DistanceKm) ?? 0m
                })
                .SingleAsync(_ct);

            var originPlaces = segments.Select(s => new VisitedPlaceProjection
            {
                PlaceId = s.OriginPlaceId,
                Name = s.OriginPlace.Name,
                CountryCode = s.OriginPlace.Country.Code,
                Latitude = s.OriginPlace.Location.Y,
                Longitude = s.OriginPlace.Location.X
            });

            var destinationPlaces = segments.Select(s => new VisitedPlaceProjection
            {
                PlaceId = s.DestinationPlaceId,
                Name = s.DestinationPlace.Name,
                CountryCode = s.DestinationPlace.Country.Code,
                Latitude = s.DestinationPlace.Location.Y,
                Longitude = s.DestinationPlace.Location.X
            });

            var uniquePlaces = await originPlaces
                .Union(destinationPlaces)
                .OrderBy(p => p.Name)
                .ThenBy(p => p.PlaceId)
                .ToListAsync(_ct);

            var originCountries = segments.Select(s => s.OriginPlace.Country.Code);
            var destinationCountries = segments.Select(s => s.DestinationPlace.Country.Code);

            var countryCodes = await originCountries
                .Union(destinationCountries)
                .OrderBy(code => code)
                .ToListAsync(_ct);

            var response = new TravelAnalyticsResponse
            {
                CompletedTrips = summary.CompletedTrips,
                TotalDistanceKm = summary.TotalDistanceKm,
                DistanceByTransport = new TransportDistanceResponse
                {
                    CarKm = summary.CarKm,
                    PlaneKm = summary.PlaneKm,
                    TrainKm = summary.TrainKm,
                    OtherKm = summary.OtherKm
                },
                UniquePlaces = uniquePlaces
                    .Select(place => new VisitedPlaceResponse
                    {
                        PlaceId = place.PlaceId,
                        Name = place.Name,
                        CountryCode = place.CountryCode,
                        Latitude = place.Latitude,
                        Longitude = place.Longitude
                    })
                    .ToList(),
                UniquePlacesCount = uniquePlaces.Count,
                VisitedCountryCodes = countryCodes,
                VisitedCountriesCount = countryCodes.Count
            };

            _logger.LogInformation(
                "Retrieved travel analytics for user ID: {UserId}, Year: {Year}",
                readableUserId,
                year);

            return Result<TravelAnalyticsResponse>.Success(
                message: "Travel analytics retrieved successfully.",
                statusCode: StatusCodes.Status200OK,
                data: response);
        }

        private static IQueryable<Domain.Models.Trip> ApplyYearFilter(
            IQueryable<Domain.Models.Trip> query,
            int? year)
        {
            if (!year.HasValue)
            {
                return query;
            }

            var (from, to) = YearRange(year.Value);

            return query.Where(t => t.StartDate >= from && t.StartDate < to);
        }

        private static IQueryable<Domain.Models.TripSegment> ApplyYearFilter(
            IQueryable<Domain.Models.TripSegment> query,
            int? year)
        {
            if (!year.HasValue)
            {
                return query;
            }

            var (from, to) = YearRange(year.Value);

            return query.Where(s => s.Trip.StartDate >= from && s.Trip.StartDate < to);
        }

        private static (DateTime From, DateTime To) YearRange(int year)
        {
            var from = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            return (from, from.AddYears(1));
        }

        private sealed class VisitedPlaceProjection
        {
            public Guid PlaceId { get; set; }
            public string Name { get; set; } = null!;
            public string CountryCode { get; set; } = null!;
            public double Latitude { get; set; }
            public double Longitude { get; set; }
        }
    }
}
