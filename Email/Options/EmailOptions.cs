// Email/Options/EmailOptions.cs
using System.Net.Mail;

namespace Email.Options
{
    public sealed class EmailOptions
    {
        public const string SectionName = "Email";

        /// <summary>"Smtp" (Mailpit / dev) or "Brevo" (REST API / prod)</summary>
        public string Provider { get; set; } = "Smtp";
        public string FromAddress { get; set; } = null!;
        public string FromName { get; set; } = null!;
        public int TimeoutSeconds { get; set; } = 10;

        public SmtpProviderOptions Smtp { get; set; } = new();
        public BrevoProviderOptions Brevo { get; set; } = new();

        public bool IsValid()
        {
            if (!MailAddress.TryCreate(FromAddress, out _)
                || string.IsNullOrWhiteSpace(FromName)
                || TimeoutSeconds is < 1 or > 60)
            {
                return false;
            }

            return Provider.ToLowerInvariant() switch
            {
                "smtp" => !string.IsNullOrWhiteSpace(Smtp.Host) && Smtp.Port is > 0 and <= 65535,
                "brevo" => !string.IsNullOrWhiteSpace(Brevo.ApiKey) && Uri.TryCreate(Brevo.BaseUrl, UriKind.Absolute, out _),
                _ => false
            };
        }
    }
}