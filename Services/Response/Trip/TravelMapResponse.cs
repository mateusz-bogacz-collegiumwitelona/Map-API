namespace Services.Response.Trip
{
    public sealed record TravelMapResponse
    {
        public required List<TravelMapCountryResponse> VisitedCountries { get; init; }
        public required List<TravelMapTripResponse> Trips { get; init; }
        public required List<TravelMapPlaceResponse> Places { get; init; }
        public MapBoundsResponse? Bounds { get; init; }
    }
}
