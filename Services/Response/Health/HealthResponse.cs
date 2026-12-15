namespace Services.Response.Health
{
    public sealed record HealthResponse
    {
        public required string Service { get; init; }
        public required string Status { get; init; }
    }
}
