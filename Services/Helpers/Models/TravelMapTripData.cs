namespace Services.Helpers.Models
{
    public sealed record TravelMapTripData
    {
        public required Guid TripId { get; init; }
        public required string Title { get; init; }
        public required DateTime StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        public required IReadOnlyList<TravelMapSegmentData> Segments { get; init; }
    }
}
