using NetTopologySuite.Geometries;

namespace Services.Helpers.Models
{
    public sealed record TravelMapPlaceData
    {
        public required Guid PlaceId { get; init; }
        public required string Name { get; init; }
        public required Point Location { get; init; }
        public required string CountryCode { get; init; }
    }
}
