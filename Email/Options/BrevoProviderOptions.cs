namespace Email.Options
{
    public sealed class BrevoProviderOptions
    {
        public string ApiKey { get; set; } = null!;
        public string BaseUrl { get; set; } = "https://api.brevo.com/v3/smtp/email";
    }
}
