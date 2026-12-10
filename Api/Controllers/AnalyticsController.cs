using Api.Configuration;
using Api.Controllers.Base;
using Api.Request.Analytics;
using Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Services.Interfaces;
using Services.Response.Analytics;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/analytics")]
    public class AnalyticsController : BaseController
    {
        [EndpointSummary("Get travel analytics of a user")]
        [EndpointDescription("Returns aggregated travel metrics for a user: completed trips, total distance, distance by transport mode, unique visited places and visited country codes. Without userId it returns the analytics of the current user. The optional year matches the calendar year of the trip start date and must be between 1950 and next year. Completed trips are trips whose end date is set and not in the future. Returns 400 when the year or userId is invalid and 404 when the user does not exist or their profile is private.")]
        [ProducesResponseType(typeof(Result<TravelAnalyticsResponse>), StatusCodes.Status200OK)]
        [HttpGet("travel")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetTravelAnalyticsAsync(
            [FromQuery] TravelAnalyticsRequest request,
            [FromServices] IAnalyticsServices analytics)
        {
            var result = await analytics.GetTravelAnalyticsAsync(
                CurrentUserId,
                request.UserId,
                request.Year);

            return HandleResult(result);
        }
    }
}
