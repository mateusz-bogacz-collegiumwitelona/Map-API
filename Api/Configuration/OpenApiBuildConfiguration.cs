using System.Reflection;

namespace Api.Configuration
{
    public static class OpenApiBuildConfiguration
    {
        public static bool IsOpenApiBuild =>
            Assembly.GetEntryAssembly()?.GetName().Name == "GetDocument.Insider";

        public static WebApplicationBuilder ConfigureOpenApiBuildDefaults(this WebApplicationBuilder builder)
        {
            if (!IsOpenApiBuild)
            {
                return builder;
            }

            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=dummy;Username=dummy;Password=dummy",
                ["JWT:Issuer"] = "openapi-dummy-issuer",
                ["JWT:Audience"] = "openapi-dummy-audience",
                ["JWT:SecretKey"] = "openapi-dummy-secret-key-at-least-32-chars!",
                ["JWT:AccessTokenExpirationMinutes"] = "60",
                ["JWT:RefreshTokenExpirationDays"] = "7",
                ["RoadRouting:BaseUrl"] = "https://example.com",
                ["RoadRouting:TimeoutSeconds"] = "10",
                ["AdminPanel:PasswordResetUrl"] = "https://example.com/reset",
                ["Email:Provider"] = "Brevo",
                ["Email:FromAddress"] = "noreply@example.com",
                ["Email:FromName"] = "Map API",
                ["Email:Brevo:ApiKey"] = "dummy-api-key",
                ["Email:Brevo:BaseUrl"] = "https://api.brevo.com/v3"
            });

            return builder;
        }
    }
}
