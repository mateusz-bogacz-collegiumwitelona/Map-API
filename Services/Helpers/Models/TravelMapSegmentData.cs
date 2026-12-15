using Domain.Enum;
using NetTopologySuite.Geometries;

namespace Services.Helpers.Models
{
    public sealed record TravelMapSegmentData
    {
        public required Guid SegmentId { get; init; }
        public required int OrderIndex { get; init; }
        public required TransportTypeEnum TransportType { get; init; }
        public required decimal DistanceKm { get; init; }
        public required bool IsFallbackRoute { get; init; }
        public required Geometry Geometry { get; init; }
        public required TravelMapPlaceData Origin { get; init; }
        public required TravelMapPlaceData Destination { get; init; }
    }
}