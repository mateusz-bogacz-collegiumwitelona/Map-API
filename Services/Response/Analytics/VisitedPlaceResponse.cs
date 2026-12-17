namespace Services.Response.Analytics
{
    public sealed record VisitedPlaceResponse
    {
        public required Guid PlaceId { get; init; }
        public required string Name { get; init; }
        public required string CountryCode { get; init; }
        public required double Latitude { get; init; }
        public required double Longitude { get; init; }
    }
}
