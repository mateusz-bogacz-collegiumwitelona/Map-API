using Api.Configuration;
using Api.Controllers.Base;
using Api.Mappers;
using Api.Request.List;
using Api.Request.Trip;
using Domain.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Services.Interfaces;
using Services.Response.Trip;

namespace Api.Controllers
{
    [ApiController]
    [Route("api/trip")]
    public class TripController : BaseController
    {
        [EndpointSummary("Get trip routes of a user")]
        [EndpointDescription("Returns the routes of all trips of a user, newest first, with stages ordered along the trip. Coordinates are simplified points with latitude and longitude, and waypoints are the intermediate points chosen for car stages. Without userId it returns the routes of the current user. The optional year matches the calendar year of the trip start date and must be between 1950 and next year. Returns 400 when the year or userId is invalid and 404 when the user does not exist or their profile is private.")]
        [ProducesResponseType(typeof(Result<List<TripRouteResponse>>), StatusCodes.Status200OK)]
        [HttpGet("routes")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetTripRoutesAsync(
            [FromQuery] TripFilterRequest request,
            [FromServices] ITripServices trips)
        {
            var result = await trips.GetTripRoutesAsync(
                CurrentUserId,
                request.UserId,
                request.Year);

            return HandleResult(result);
        }

        [EndpointSummary("Get visited countries of a user")]
        [EndpointDescription("Returns the countries visited by a user, ordered by name, with the places visited there and the trips that went through them. Without userId it returns the countries of the current user. The optional year matches the calendar year of the trip start date and must be between 1950 and next year. Returns 400 when the year or userId is invalid and 404 when the user does not exist or their profile is private.")]
        [ProducesResponseType(typeof(Result<List<VisitedCountryResponse>>), StatusCodes.Status200OK)]
        [HttpGet("visited-countries")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetVisitedCountriesAsync(
            [FromQuery] TripFilterRequest request,
            [FromServices] ITripServices trips)
        {
            var result = await trips.GetVisitedCountriesAsync(
                CurrentUserId,
                request.UserId,
                request.Year);

            return HandleResult(result);
        }

        [EndpointSummary("Get paginated list of user trips")]
        [EndpointDescription("Returns a paginated, chronologically sorted list of trips for a user (newest first by default). Without userId it returns the trips of the current user; another user's trips are returned only when their profile is public. Each item includes header details, summed distance across all active segments, and distinct transport modes used. Supports optional case-insensitive, accent-insensitive search by title or description, and sorting by startDate, endDate, or title. Returns 404 when the user does not exist or their profile is private.")]
        [ProducesResponseType(typeof(Result<PagedResult<TripSummaryResponse>>), StatusCodes.Status200OK)]
        [HttpGet]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetUserTripsAsync(
            [FromServices] ITripServices trips,
            [FromServices] ListMapper mapper,
            [FromQuery] BasicListRequest request,
            [FromQuery] Guid? userId)
        {
            var result = await trips.GetUserTripsAsync(
                mapper.MapBasicList(request),
                CurrentUserId,
                userId);

            return HandleResult(result);
        }

        [EndpointSummary("Get details of a trip")]
        [EndpointDescription("Returns the complete trip details, including description, dates and ordered segments with endpoint names, coordinates and the waypoints of car stages. The trip owner always has access; another user can access it only when the owner's profile is public. Returns 404 when the trip does not exist or its owner's profile is private.")]
        [ProducesResponseType(typeof(Result<TripDetailsResponse>), StatusCodes.Status200OK)]
        [HttpGet("details/{tripId:guid}")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetTripDetailsAsync(
            [FromRoute] Guid tripId,
            [FromServices] ITripServices trips)
        {
            var result = await trips.GetTripDetailsAsync(CurrentUserId, tripId);
            return HandleResult(result);
        }

        [EndpointSummary("Create a trip")]
        [EndpointDescription("Creates a trip for the authenticated user with its header and ordered route segments. Segment order follows the order in the request. A trip can have up to 30 segments. Car stages can have up to 10 ordered waypoints and follow roads through them; other transport types are stored as straight lines. When the road route cannot be calculated, a car stage is stored as a straight line through its points and marked as a fallback route; once the routing provider is unavailable, the remaining car stages of the request are stored that way without calling it again. Returns 201 when created, 400 when the date range, route points, waypoints or segment list is invalid and 429 when more than 10 trips are created or updated within a minute.")]
        [ProducesResponseType(typeof(Result<TripDetailsResponse>), StatusCodes.Status201Created)]
        [HttpPost("create")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        [EnableRateLimiting(RateLimitingConfiguration.TripWritePolicy)]
        public async Task<IActionResult> CreateTripAsync(
        [FromBody] UpsertTripRequest request,
        [FromServices] ITripServices trips,
        [FromServices] TripMapper mapper)
        {
            var result = await trips.CreateTripAsync(
                CurrentUserId,
                mapper.MapUpsertTrip(request));

            return HandleResult(result);
        }

        [EndpointSummary("Update a trip")]
        [EndpointDescription("Replaces the header and ordered segments of a trip owned by the authenticated user. The update is performed atomically. A trip can have up to 30 segments. Unchanged stages keep their saved route; a car stage is routed again only when it is new or its waypoints changed. Car stages can have up to 10 ordered waypoints. Returns 400 when the request is invalid, 404 when the trip does not exist, 403 when it belongs to another user and 429 when more than 10 trips are created or updated within a minute.")]
        [ProducesResponseType(typeof(Result<TripDetailsResponse>), StatusCodes.Status200OK)]
        [HttpPut("update/{tripId:guid}")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        [EnableRateLimiting(RateLimitingConfiguration.TripWritePolicy)]
        public async Task<IActionResult> UpdateTripAsync(
        [FromRoute] Guid tripId,
        [FromBody] UpsertTripRequest request,
        [FromServices] ITripServices trips,
        [FromServices] TripMapper mapper)
        {
            var result = await trips.UpdateTripAsync(
                CurrentUserId,
                tripId,
                mapper.MapUpsertTrip(request));

            return HandleResult(result);
        }

        [EndpointSummary("Delete a trip")]
        [EndpointDescription("Soft-deletes a trip owned by the authenticated user and its active segments. It removes the trip's visited-country associations while preserving countries supported by other trips. Returns 404 when the trip does not exist and 403 when it belongs to another user.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpDelete("delete/{tripId:guid}")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> DeleteTripAsync(
            [FromRoute] Guid tripId,
            [FromServices] ITripServices trips)
        {
            var result = await trips.DeleteTripAsync(CurrentUserId, tripId);
            return HandleResult(result);
        }

        [EndpointSummary("Save the route of a trip segment")]
        [EndpointDescription("Stores the route calculated on the device for one stage of the current user's trip, together with its distance in kilometers, so trip queries return it directly instead of routing again. Coordinates are points with latitude and longitude ordered from the origin to the destination of the segment, between 2 and 10000 points. Consecutive duplicate points are ignored and at least 2 distinct points must remain. The route must start within 10 km of the segment origin and end within 10 km of its destination. The distance must be between 0.01 and 40075 km, cannot be shorter than the length of the route line and cannot be more than 1.5 times that length. For a fallback route the distance must match the length of the line. Car stages are routed by the server, so their routes cannot be uploaded. Returns 400 when the route or distance is invalid or the stage is a car stage, 404 when the segment does not exist and 403 when it belongs to another user. Available only for accounts with the User role.")]
        [ProducesResponseType(typeof(Result), StatusCodes.Status200OK)]
        [HttpPut("segments/{segmentId:guid}/route")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> UpdateSegmentRouteAsync(
            [FromRoute] Guid segmentId,
            [FromServices] ITripServices trips,
            [FromServices] TripMapper mapper,
            [FromBody] UpdateSegmentRouteRequest request)
        {
            var result = await trips.UpdateSegmentRouteAsync(CurrentUserId, segmentId, mapper.MapUpdateSegmentRoute(request));
            return HandleResult(result);
        }

        [EndpointSummary("Get aggregated travel map data of a user")]
        [EndpointDescription("Returns aggregated travel map data for a user, including resolved visited countries (origin, destination, and cross-border land routes), trips with simplified Google-encoded polylines per segment, deduplicated place coordinates, and overall bounding box coordinates. Without userId it returns the travel map of the current user. The optional year matches the calendar year of the trip start date and must be between 1950 and next year. Returns 400 when the year or userId is invalid and 404 when the user does not exist or their profile is private.")]
        [ProducesResponseType(typeof(Result<TravelMapResponse>), StatusCodes.Status200OK)]
        [HttpGet("travel-map")]
        [Authorize(Policy = AuthorizationConfiguration.UserPolicy)]
        public async Task<IActionResult> GetTravelMapAsync(
            [FromQuery] TripFilterRequest request,
            [FromServices] ITripServices trips)
        {
            var result = await trips.GetTravelMapAsync(
                CurrentUserId,
                request.UserId,
                request.Year);

            return HandleResult(result);
        }
    }
}
