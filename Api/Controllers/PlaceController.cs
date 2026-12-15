using Api.Configuration;
using Api.Controllers.Base;
using Api.Mappers;
using Api.Request.Place;
using Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Services.Interfaces;
using Services.Response.Place;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/place")]
    [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
    public class PlaceController : BaseController
    {
        [EndpointSummary("Search places")]
        [EndpointDescription("Searches the available place catalogue by the beginning of a place name. Returns up to 10 matches with country and coordinates. The query must contain between 2 and 100 characters.")]
        [ProducesResponseType(
            typeof(Result<List<PlaceSearchResponse>>),
            StatusCodes.Status200OK)]
        [HttpGet("search")]
        public async Task<IActionResult> SearchPlacesAsync(
            [FromQuery] PlaceSearchRequest request,
            [FromServices] IPlaceServices places,
            [FromServices] PlaceMapper mapper)
        {
            var result = await places.SearchPlacesAsync(mapper.MapSearch(request));
            return HandleResult(result);
        }

        [EndpointSummary("Resolve external place")]
        [EndpointDescription("Resolves a place selected from external geocoding (OSM/Photon). Returns an existing place if its OsmId is already stored, or creates a new non-catalog place and returns its ID and metadata.")]
        [ProducesResponseType(typeof(Result<PlaceSearchResponse>), StatusCodes.Status200OK)]
        [ProducesResponseType(typeof(Result<PlaceSearchResponse>), StatusCodes.Status201Created)]
        [ProducesResponseType(typeof(Result), StatusCodes.Status429TooManyRequests)]
        [EnableRateLimiting(RateLimitingConfiguration.PlaceResolvePolicy)]
        [HttpPost("resolve")]
        public async Task<IActionResult> ResolvePlaceAsync(
            [FromBody] ResolvePlaceRequest request,
            [FromServices] IPlaceServices places,
            [FromServices] PlaceMapper mapper)
        {
            var result = await places.ResolvePlaceAsync(mapper.MapResolve(request));
            return HandleResult(result);
        }
    }
}