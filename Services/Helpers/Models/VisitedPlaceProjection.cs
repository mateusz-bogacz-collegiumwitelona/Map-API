namespace Services.Helpers.Models
{
    internal sealed record VisitedPlaceProjection
    {
        public Guid PlaceId { get; init; }
        public string Name { get; init; } = null!;
        public string CountryCode { get; init; } = null!;
        public double Latitude { get; init; }
        public double Longitude { get; init; }
    }
}
