using Email.Options;
using Email.Templates;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;

namespace Email
{
    public sealed class SmtpEmailService : EmailServiceBase
    {
        private const int ImplicitTlsPort = 465;
        private readonly EmailOptions _options;
        private readonly ILogger<SmtpEmailService> _logger;

        public SmtpEmailService(IOptions<EmailOptions> options, ILogger<SmtpEmailService> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        protected override async Task SendAsync(string toEmail, EmailContent content, CancellationToken cancellationToken)
        {
            var message = new MimeMessage();
            message.From.Add(new MailboxAddress(_options.FromName, _options.FromAddress));
            message.To.Add(MailboxAddress.Parse(toEmail));
            message.Subject = content.Subject;
            message.Body = new BodyBuilder { HtmlBody = content.HtmlBody, TextBody = content.TextBody }.ToMessageBody();

            using var client = new SmtpClient
            {
                Timeout = _options.TimeoutSeconds * 1000
            };

            var socketOptions = GetSecureSocketOptions(_options.Smtp);

            await client.ConnectAsync(_options.Smtp.Host, _options.Smtp.Port, socketOptions, cancellationToken);

            if (!string.IsNullOrWhiteSpace(_options.Smtp.Username))
            {
                await client.AuthenticateAsync(_options.Smtp.Username, _options.Smtp.Password ?? string.Empty, cancellationToken);
            }

            await client.SendAsync(new SendRequest(message), cancellationToken);
            await client.DisconnectAsync(true, cancellationToken);

            _logger.LogInformation("Email '{Subject}' sent via SMTP ({Host}:{Port}).", content.Subject, _options.Smtp.Host, _options.Smtp.Port);
        }

        public static SecureSocketOptions GetSecureSocketOptions(SmtpProviderOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.Username))
            {
                return SecureSocketOptions.Auto;
            }

            return options.Port == ImplicitTlsPort ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
        }
    }
}
