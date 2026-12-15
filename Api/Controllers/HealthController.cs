using Api.Configuration;
using Api.Controllers.Base;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Services.Interfaces;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/health")]
    [EnableRateLimiting(RateLimitingConfiguration.AuthPolicy)]
    public class HealthController : BaseController
    {
        [HttpGet]
        [AllowAnonymous]
        [EndpointSummary("Get the health status of the application")]
        public async Task<IActionResult> GetHealthStatus([FromServices] IHealthService health)
        {
            var result = await health.GetHealthStatusAsync();
            return HandleResult(result);
        }
    }
}
