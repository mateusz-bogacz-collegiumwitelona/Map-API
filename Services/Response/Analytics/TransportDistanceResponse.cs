namespace Services.Response.Analytics
{
    public sealed record TransportDistanceResponse
    {
        public decimal CarKm { get; init; }
        public decimal PlaneKm { get; init; }
        public decimal TrainKm { get; init; }
        public decimal OtherKm { get; init; }
    }
}
