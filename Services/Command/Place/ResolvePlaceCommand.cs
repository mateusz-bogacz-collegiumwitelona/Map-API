using NetTopologySuite.Geometries;

namespace Services.Command.Place
{
    public sealed record ResolvePlaceCommand
    {
        public required string OsmId { get; init; }
        public required string Name { get; init; }
        public required string CountryCode { get; init; }
        public required Point Location { get; init; }
    }
}
