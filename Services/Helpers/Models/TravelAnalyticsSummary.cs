namespace Services.Helpers.Models
{
    internal sealed record TravelAnalyticsSummary
    {
        public int CompletedTrips { get; init; }
        public decimal TotalDistanceKm { get; init; }
        public decimal CarKm { get; init; }
        public decimal PlaneKm { get; init; }
        public decimal TrainKm { get; init; }
        public decimal OtherKm { get; init; }
    }
}
