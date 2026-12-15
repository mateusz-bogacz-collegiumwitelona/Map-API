using Services.Helpers.Models;
using Services.Response.Analytics;

namespace Services.Mappings
{
    internal static class AnalyticsMappings
    {
        internal static TravelAnalyticsResponse ToResponse(
            this TravelAnalyticsSummary summary,
            IReadOnlyList<VisitedPlaceProjection> uniquePlaces,
            IReadOnlyList<string> countryCodes)
            => new()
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
                    .Select(place => place.ToResponse())
                    .ToList(),
                UniquePlacesCount = uniquePlaces.Count,
                VisitedCountryCodes = countryCodes,
                VisitedCountriesCount = countryCodes.Count
            };

        internal static VisitedPlaceResponse ToResponse(this VisitedPlaceProjection place)
            => new()
            {
                PlaceId = place.PlaceId,
                Name = place.Name,
                CountryCode = place.CountryCode,
                Latitude = place.Latitude,
                Longitude = place.Longitude
            };
    }
}
