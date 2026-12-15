namespace Services.Response.Trip
{
    public sealed record TravelMapCountryResponse
    {
        public required string IsoCode { get; init; }
        public required int TripCount { get; init; }
        public required DateTime FirstVisitedAt { get; init; }
        public required DateTime LastVisitedAt { get; init; }
    }
}
