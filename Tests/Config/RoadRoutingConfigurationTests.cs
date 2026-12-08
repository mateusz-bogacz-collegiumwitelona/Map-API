using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Services;
using Services.Interfaces;
using Services.Options;

namespace Tests.Config
{
    public class RoadRoutingConfigurationTests
    {
        #region Configuration and Setup
        private static ServiceProvider CreateProvider(string? baseUrl, string? timeoutSeconds, string? apiKey = null)
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["RoadRouting:BaseUrl"] = baseUrl,
                    ["RoadRouting:TimeoutSeconds"] = timeoutSeconds,
                    ["RoadRouting:ApiKey"] = apiKey
                })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddApplicationServices(configuration);

            return services.BuildServiceProvider();
        }
        #endregion

        #region AddApplicationServices Tests
        [Test]
        [Arguments("https://api.heigit.org/openrouteservice")]
        [Arguments("https://api.heigit.org/openrouteservice/")]
        public async Task AddApplicationServices_WhenRoadRoutingIsConfigured_ShouldSetBaseAddressAndTimeout(string baseUrl)
        {
            // Arrange
            using var provider = CreateProvider(baseUrl, "7", "test-api-key");

            // Act
            var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(IRoadRoutingServices));

            // Assert
            await Assert.That(client.BaseAddress!.ToString()).IsEqualTo("https://api.heigit.org/openrouteservice/");
            await Assert.That(client.Timeout).IsEqualTo(TimeSpan.FromSeconds(7));
        }

        [Test]
        public async Task AddApplicationServices_WhenRoadRoutingIsConfigured_ShouldResolveRoadRoutingServices()
        {
            // Arrange
            using var provider = CreateProvider("https://api.heigit.org/openrouteservice", "5");
            using var scope = provider.CreateScope();

            // Act
            var roadRouting = scope.ServiceProvider.GetService<IRoadRoutingServices>();

            // Assert
            await Assert.That(roadRouting).IsNotNull();
        }

        [Test]
        [Arguments(null)]
        [Arguments("")]
        public async Task AddApplicationServices_WhenApiKeyIsMissing_ShouldStillAcceptRoadRoutingOptions(string? apiKey)
        {
            // Arrange
            using var provider = CreateProvider("https://api.heigit.org/openrouteservice", "5", apiKey);

            // Act
            var options = provider.GetRequiredService<IOptions<RoadRoutingOptions>>().Value;

            // Assert
            await Assert.That(options.TimeoutSeconds).IsEqualTo(5);
        }

        [Test]
        [Arguments(null, "5")]
        [Arguments("", "5")]
        [Arguments("api.heigit.org/openrouteservice", "5")]
        [Arguments("ftp://api.heigit.org/openrouteservice", "5")]
        [Arguments("https://api.heigit.org/openrouteservice", "0")]
        [Arguments("https://api.heigit.org/openrouteservice", "61")]
        public async Task AddApplicationServices_WhenRoadRoutingOptionsAreInvalid_ShouldFailValidation(string? baseUrl, string timeoutSeconds)
        {
            // Arrange
            using var provider = CreateProvider(baseUrl, timeoutSeconds);

            // Act & Assert
            await Assert.That(() => provider.GetRequiredService<IOptions<RoadRoutingOptions>>().Value)
                .Throws<OptionsValidationException>()
                .WithMessage(RoadRoutingOptionsValidation.ErrorMessage);
        }
        #endregion
    }
}
