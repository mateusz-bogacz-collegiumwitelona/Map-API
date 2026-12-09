namespace Api.Request.Place
{
    public sealed record ResolvePlaceRequest
    {
        public required long OsmId { get; init; }
        public required string Name { get; init; }
        public double? Latitude { get; init; }
        public double? Longitude { get; init; }
        public required string CountryCode { get; init; }
    }
}
