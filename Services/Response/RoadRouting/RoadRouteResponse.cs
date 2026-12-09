using NetTopologySuite.Geometries;

namespace Services.Response.RoadRouting
{
    public sealed record RoadRouteResponse
    {
        public required LineString Geometry { get; init; }
        public required decimal DistanceKm { get; init; }
        public required bool IsFallbackRoute { get; init; }
        public bool IsProviderUnavailable { get; init; }
    }
}
