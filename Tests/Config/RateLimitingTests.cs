using Api.Configuration;
using Api.Controllers;
using Domain.Common;
using Domain.Const;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;

namespace Tests.Config
{
    public class RateLimitingTests
    {
        #region Endpoint Attributes
        [Test]
        [Arguments(nameof(TripController.CreateTripAsync))]
        [Arguments(nameof(TripController.UpdateTripAsync))]
        public async Task TripWriteEndpoints_ShouldUseTripWritePolicy(string actionName)
        {
            // Arrange
            var action = typeof(TripController).GetMethod(actionName)!;

            // Act
            var attribute = action.GetCustomAttribute<EnableRateLimitingAttribute>();

            // Assert
            await Assert.That(attribute).IsNotNull();
            await Assert.That(attribute!.PolicyName).IsEqualTo(RateLimitingConfiguration.TripWritePolicy);
        }

        [Test]
        public async Task PlaceResolveEndpoint_ShouldUsePlaceResolvePolicy()
        {
            // Arrange
            var action = typeof(PlaceController).GetMethod(nameof(PlaceController.ResolvePlaceAsync))!;

            // Act
            var attribute = action.GetCustomAttribute<EnableRateLimitingAttribute>();

            // Assert
            await Assert.That(attribute).IsNotNull();
            await Assert.That(attribute!.PolicyName).IsEqualTo(RateLimitingConfiguration.PlaceResolvePolicy);
        }
        #endregion

        #region Policy Limits (Happy & Unhappy Paths)
        [Test]
        [Arguments(RateLimitingConfiguration.AuthPolicy, 10)]
        [Arguments(RateLimitingConfiguration.EmailResendPolicy, 1)]
        [Arguments(RateLimitingConfiguration.ReportPolicy, 3)]
        [Arguments(RateLimitingConfiguration.TripWritePolicy, 10)]
        [Arguments(RateLimitingConfiguration.PlaceResolvePolicy, 60)]
        public async Task Policy_ShouldAllowRequestsWithinLimitAndRejectExcessWith429(
            string policyName,
            int permitLimit)
        {
            // Arrange
            using var host = await CreateRateLimitedHostAsync();
            var client = host.GetTestClient();

            // Act & Assert 
            for (var i = 0; i < permitLimit; i++)
            {
                var allowedResponse = await client.GetAsync($"/test/{policyName}");
                await Assert.That(allowedResponse.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            // Act
            var rejectedResponse = await client.GetAsync($"/test/{policyName}");
            var payload = await rejectedResponse.Content.ReadFromJsonAsync<Result>();

            // Assert
            await Assert.That(rejectedResponse.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
            await Assert.That(payload).IsNotNull();
            await Assert.That(payload!.IsSuccess).IsFalse();
            await Assert.That(payload.StatusCode).IsEqualTo(StatusCodes.Status429TooManyRequests);
            await Assert.That(payload.ErrorCode).IsEqualTo(ErrorCodes.TooManyRequests);
        }
        #endregion

        #region Partitioning
        [Test]
        public async Task AuthPolicy_ShouldPartitionByClientIpAddress()
        {
            // Arrange
            using var host = await CreateRateLimitedHostAsync();
            var client = host.GetTestClient();

            for (var i = 0; i < 10; i++)
            {
                var ok = await SendWithIpAsync(client, $"/test/{RateLimitingConfiguration.AuthPolicy}", "10.0.0.1");
                await Assert.That(ok.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            // Act
            var blockedSameIp = await SendWithIpAsync(client, $"/test/{RateLimitingConfiguration.AuthPolicy}", "10.0.0.1");
            var allowedOtherIp = await SendWithIpAsync(client, $"/test/{RateLimitingConfiguration.AuthPolicy}", "10.0.0.2");

            // Assert
            await Assert.That(blockedSameIp.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
            await Assert.That(allowedOtherIp.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }

        [Test]
        public async Task PlaceResolvePolicy_ShouldPartitionByAuthenticatedUserId()
        {
            // Arrange 
            using var host = await CreateRateLimitedHostAsync();
            var client = host.GetTestClient();

            var userA = Guid.NewGuid().ToString();
            var userB = Guid.NewGuid().ToString();

            for (var i = 0; i < 60; i++)
            {
                var ok = await SendAsUserAsync(client, $"/test/{RateLimitingConfiguration.PlaceResolvePolicy}", userA);
                await Assert.That(ok.StatusCode).IsEqualTo(HttpStatusCode.OK);
            }

            // Act
            var blockedUserA = await SendAsUserAsync(client, $"/test/{RateLimitingConfiguration.PlaceResolvePolicy}", userA);
            var allowedUserB = await SendAsUserAsync(client, $"/test/{RateLimitingConfiguration.PlaceResolvePolicy}", userB);

            // Assert
            await Assert.That(blockedUserA.StatusCode).IsEqualTo(HttpStatusCode.TooManyRequests);
            await Assert.That(allowedUserB.StatusCode).IsEqualTo(HttpStatusCode.OK);
        }
        #endregion

        #region Helpers
        private static async Task<IHost> CreateRateLimitedHostAsync()
        {
            var hostBuilder = new HostBuilder()
                .ConfigureWebHost(webHost =>
                {
                    webHost.UseTestServer();
                    webHost.ConfigureServices(services =>
                    {
                        services.AddRouting();
                        services.AddRateLimitingConfiguration();
                    });
                    webHost.Configure(app =>
                    {
                        app.Use(async (context, next) =>
                        {
                            if (context.Request.Headers.TryGetValue("X-Test-IP", out var ip)
                                && IPAddress.TryParse(ip, out var parsedIp))
                            {
                                context.Connection.RemoteIpAddress = parsedIp;
                            }

                            if (context.Request.Headers.TryGetValue("X-Test-UserId", out var userId))
                            {
                                var identity = new ClaimsIdentity(
                                    [new Claim(ClaimTypes.NameIdentifier, userId!)],
                                    "TestAuth");
                                context.User = new ClaimsPrincipal(identity);
                            }

                            await next();
                        });

                        app.UseRouting();
                        app.UseRateLimiter();
                        app.UseEndpoints(endpoints =>
                        {
                            foreach (var policy in new[]
                            {
                                RateLimitingConfiguration.AuthPolicy,
                                RateLimitingConfiguration.EmailResendPolicy,
                                RateLimitingConfiguration.ReportPolicy,
                                RateLimitingConfiguration.TripWritePolicy,
                                RateLimitingConfiguration.PlaceResolvePolicy
                            })
                            {
                                endpoints.MapGet($"/test/{policy}", () => Results.Ok())
                                    .RequireRateLimiting(policy);
                            }
                        });
                    });
                });

            return await hostBuilder.StartAsync();
        }

        private static Task<HttpResponseMessage> SendWithIpAsync(HttpClient client, string path, string ip)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("X-Test-IP", ip);
            return client.SendAsync(request);
        }

        private static Task<HttpResponseMessage> SendAsUserAsync(HttpClient client, string path, string userId)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("X-Test-UserId", userId);
            return client.SendAsync(request);
        }
        #endregion
    }
}