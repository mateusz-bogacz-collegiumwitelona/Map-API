using Services.Response.Trip;

namespace Services.Command.RoadRouting
{
    public sealed record RoadRouteCommand
    {
        public required GeoCoordinate Origin { get; init; }
        public required GeoCoordinate Destination { get; init; }
        public IReadOnlyList<GeoCoordinate> Waypoints { get; init; } = [];
    }
}
