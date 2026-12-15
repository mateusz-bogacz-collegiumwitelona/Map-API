using Domain.Enum;

namespace Services.Response.Trip
{
    public sealed record TravelMapSegmentResponse
    {
        public required Guid SegmentId { get; init; }
        public required int OrderIndex { get; init; }
        public required TransportTypeEnum TransportType { get; init; }
        public required bool IsFallbackRoute { get; init; }
        public required string EncodedPolyline { get; init; }
    }
}
