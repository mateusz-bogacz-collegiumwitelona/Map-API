using Email.Options;
using Email.Templates;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System;
using System.Collections.Generic;
using System.Net.Http.Json;
using System.Text;

namespace Email
{
    public sealed class BrevoEmailService : EmailServiceBase
    {
        private readonly HttpClient _httpClient;
        private readonly EmailOptions _options;
        private readonly ILogger<BrevoEmailService> _logger;

        public BrevoEmailService(HttpClient httpClient, IOptions<EmailOptions> options, ILogger<BrevoEmailService> logger)
        {
            _httpClient = httpClient;
            _options = options.Value;
            _logger = logger;
            _httpClient.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
        }

        protected override async Task SendAsync(string toEmail, EmailContent content, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.Brevo.BaseUrl);
            request.Headers.Add("api-key", _options.Brevo.ApiKey);
            request.Headers.Add("Accept", "application/json");

            request.Content = JsonContent.Create(new
            {
                sender = new { name = _options.FromName, email = _options.FromAddress },
                to = new[] { new { email = toEmail } },
                subject = content.Subject,
                htmlContent = content.HtmlBody,
                textContent = content.TextBody
            });

            using var response = await _httpClient.SendAsync(request, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogError("Brevo API failed ({StatusCode}): {ErrorBody}", (int)response.StatusCode, errorBody);
                response.EnsureSuccessStatusCode();
            }

            _logger.LogInformation("Email '{Subject}' sent via Brevo API.", content.Subject);
        }
    }
}
