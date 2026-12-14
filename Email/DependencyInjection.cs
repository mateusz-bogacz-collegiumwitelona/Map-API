using Email.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Services.Interfaces;

namespace Email
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddEmailServices(this IServiceCollection services, IConfiguration configuration)
        {
            var emailSection = configuration.GetSection(EmailOptions.SectionName);

            services.AddOptions<EmailOptions>()
                .Bind(emailSection)
                .Validate(EmailOptionsValidation.IsValid, EmailOptionsValidation.ErrorMessage)
                .ValidateOnStart();

            var provider = emailSection.GetValue<string>(nameof(EmailOptions.Provider)) ?? "Smtp";

            if (provider.Equals("Brevo", StringComparison.OrdinalIgnoreCase))
            {
                services.AddHttpClient<IEmailService, BrevoEmailService>();
            }
            else
            {
                services.AddScoped<IEmailService, SmtpEmailService>();
            }

            return services;
        }
    }
}