namespace Email.Options
{
    public sealed record BrevoProviderOptions
    {
        public  string ApiKey { get; init; } = string.Empty;
        public string BaseUrl { get; init; } = "https://api.brevo.com/v3/smtp/email";
    }
}
