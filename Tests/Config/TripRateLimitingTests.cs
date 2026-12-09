using Api.Configuration;
using Api.Controllers;
using Microsoft.AspNetCore.RateLimiting;
using System.Reflection;

namespace Tests.Config
{
    public class TripRateLimitingTests
    {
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
    }
}
