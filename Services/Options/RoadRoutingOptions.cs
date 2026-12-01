namespace Services.Options
{
    public sealed class RoadRoutingOptions
    {
        public const string SectionName = "RoadRouting";

        public string BaseUrl { get; set; } = null!;
        public string? ApiKey { get; set; }
        public int TimeoutSeconds { get; set; }

        public bool IsValid()
            => Uri.TryCreate(BaseUrl, UriKind.Absolute, out var baseUri)
                && (baseUri.Scheme == Uri.UriSchemeHttps || baseUri.Scheme == Uri.UriSchemeHttp)
                && TimeoutSeconds is > 0 and <= 60;
    }
}
