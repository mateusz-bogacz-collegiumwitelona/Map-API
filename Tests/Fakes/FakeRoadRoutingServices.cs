using Domain.Const;
using NetTopologySuite.Geometries;
using Services.Command.RoadRouting;
using Services.Helpers;
using Services.Interfaces;
using Services.Response.RoadRouting;

namespace Tests.Fakes
{
    internal class FakeRoadRoutingServices : IRoadRoutingServices
    {
        public List<RoadRouteCommand> Commands { get; } = [];

        public List<RoadRouteCommand> FallbackCommands { get; } = [];

        public Func<RoadRouteCommand, RoadRouteResponse>? Route { get; set; }

        public Task<RoadRouteResponse> GetRoadRouteAsync(RoadRouteCommand command)
        {
            Commands.Add(command);

            return Task.FromResult(Route?.Invoke(command) ?? CreateStraightLine(command));
        }

        public RoadRouteResponse GetFallbackRoute(RoadRouteCommand command)
        {
            FallbackCommands.Add(command);

            return CreateStraightLine(command);
        }

        private static RoadRouteResponse CreateStraightLine(RoadRouteCommand command)
        {
            var points = new[] { command.Origin }
                .Concat(command.Waypoints)
                .Append(command.Destination)
                .ToList();

            var distanceKm = 0d;

            for (var index = 1; index < points.Count; index++)
            {
                distanceKm += GeoDistanceHelper.HaversineKm(
                    points[index - 1].Latitude,
                    points[index - 1].Longitude,
                    points[index].Latitude,
                    points[index].Longitude);
            }

            return new RoadRouteResponse
            {
                Geometry = new LineString(points
                    .Select(point => new Coordinate(point.Longitude, point.Latitude))
                    .ToArray())
                { SRID = GeoConst.SRID },
                DistanceKm = decimal.Round((decimal)distanceKm, 2, MidpointRounding.AwayFromZero),
                IsFallbackRoute = true
            };
        }
    }
}
