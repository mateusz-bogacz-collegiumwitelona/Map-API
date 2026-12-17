namespace Services.Response.Analytics
{
    public sealed record TravelAnalyticsResponse
    {
        public required int CompletedTrips { get; init; }
        public required decimal TotalDistanceKm { get; init; }
        public required TransportDistanceResponse DistanceByTransport { get; init; }
        public required IReadOnlyList<VisitedPlaceResponse> UniquePlaces { get; init; }
        public required int UniquePlacesCount { get; init; }
        public required IReadOnlyList<string> VisitedCountryCodes { get; init; }
        public required int VisitedCountriesCount { get; init; }
    }
}
