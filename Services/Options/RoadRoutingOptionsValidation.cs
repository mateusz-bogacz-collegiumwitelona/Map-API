namespace Services.Options
{
    public static class RoadRoutingOptionsValidation
    {
        public const string ErrorMessage =
            "Road routing configuration is incomplete. Configure RoadRouting:BaseUrl (an absolute http or https URL, " +
            "RoadRouting__BaseUrl in environment variables) and RoadRouting:TimeoutSeconds (1-60). " +
            "RoadRouting:ApiKey is optional, without it every route falls back to a straight line.";

        public static bool IsValid(RoadRoutingOptions options)
            => options.IsValid();
    }
}
