using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Services.Accessors;
using Services.Accessors.Interfaces;
using Services.Interfaces;
using Services.Interfaces.Auth;
using Services.Options;
using Services.Services;
using Services.Services.Auth;

namespace Services
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplicationServices(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddScoped<ICancellationTokenAccessor, HttpCancellationTokenAccessor>();
            services.AddScoped<IResourceAuthorizationServices, ResourceAuthorizationServices>();

            services.AddOptions<JwtOptions>()
                .Bind(configuration.GetSection(JwtOptions.SectionName))
                .Validate(JwtOptionsValidation.IsValid, JwtOptionsValidation.ErrorMessage)
                .ValidateOnStart();

            services.AddOptions<RoadRoutingOptions>()
                .Bind(configuration.GetSection(RoadRoutingOptions.SectionName))
                .Validate(RoadRoutingOptionsValidation.IsValid, RoadRoutingOptionsValidation.ErrorMessage)
                .ValidateOnStart();

            services.AddHttpClient<IRoadRoutingServices, RoadRoutingServices>((serviceProvider, client) =>
            {
                var options = serviceProvider.GetRequiredService<IOptions<RoadRoutingOptions>>().Value;

                client.BaseAddress = new Uri($"{options.BaseUrl.TrimEnd('/')}/");
                client.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MAP-API");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/geo+json");
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            });

            services.AddScoped<ITokenService, TokenService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<IUserServices, UserServices>();
            services.AddScoped<IAccountServices, AccountServices>();
            services.AddScoped<IAdminServices, AdminServices>();
            services.AddScoped<IHealthService, HealthService>();

            services.AddOptions<AdminPanelOptions>()
                .Bind(configuration.GetSection(AdminPanelOptions.SectionName))
                .Validate(
                    AdminPanelOptionsValidation.IsValid,
                    AdminPanelOptionsValidation.ErrorMessage)
                .ValidateOnStart();
            services.AddScoped<ITripServices, TripServices>();
            services.AddScoped<IPlaceServices, PlaceServices>();
            services.AddScoped<IBanServices, BanServices>();
            services.AddScoped<IAnalyticsServices, AnalyticsServices>();
            return services;
        }
    }
}
