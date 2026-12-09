using Services.Command.RoadRouting;
using Services.Response.RoadRouting;

namespace Services.Interfaces
{
    public interface IRoadRoutingServices
    {
        Task<RoadRouteResponse> GetRoadRouteAsync(RoadRouteCommand command);
        RoadRouteResponse GetFallbackRoute(RoadRouteCommand command);
    }
}
