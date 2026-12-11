using Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/health")]
    [EnableRateLimiting(RateLimitingConfiguration.AuthPolicy)]
    public class HealthController : ControllerBase
    {
        [HttpGet]
        [AllowAnonymous]
        [EndpointSummary("Get the health status of the application")]
        public async Task<IActionResult> GetHealthStatus()
        {
            return Ok(new { status = "Healthy" });
        }
    }
}
