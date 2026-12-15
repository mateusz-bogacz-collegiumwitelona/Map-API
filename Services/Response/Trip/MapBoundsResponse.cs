namespace Services.Response.Trip
{
    public sealed record MapBoundsResponse
    {
        public required double MinLatitude { get; init; }
        public required double MaxLatitude { get; init; }
        public required double MinLongitude { get; init; }
        public required double MaxLongitude { get; init; }
    }
}
