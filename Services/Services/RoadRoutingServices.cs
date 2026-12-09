using Domain.Const;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetTopologySuite.Features;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO.Converters;
using NetTopologySuite.Simplify;
using Services.Accessors.Interfaces;
using Services.Command.RoadRouting;
using Services.Helpers;
using Services.Interfaces;
using Services.Options;
using Services.Response.RoadRouting;
using Services.Response.Trip;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace Services.Services
{
    public class RoadRoutingServices : IRoadRoutingServices
    {
        private const string DirectionsPath = "v2/directions/driving-car/geojson";

        private static readonly JsonSerializerOptions GeoJsonOptions = CreateGeoJsonOptions();

        private readonly HttpClient _httpClient;
        private readonly RoadRoutingOptions _options;
        private readonly ILogger<RoadRoutingServices> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;

        private CancellationToken _ct => _ctAccessor.Token;

        public RoadRoutingServices(
            HttpClient httpClient,
            IOptions<RoadRoutingOptions> options,
            ILogger<RoadRoutingServices> logger,
            ICancellationTokenAccessor ctAccessor)
        {
            _httpClient = httpClient;
            _options = options.Value;
            _logger = logger;
            _ctAccessor = ctAccessor;
        }

        public async Task<RoadRouteResponse> GetRoadRouteAsync(RoadRouteCommand command)
        {
            var points = ToPoints(command);

            if (string.IsNullOrWhiteSpace(_options.ApiKey))
            {
                _logger.LogWarning("Road routing API key is not configured. Using a straight-line route through {Count} points", points.Count);
                return CreateFallbackRoute(points, isProviderUnavailable: true);
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, DirectionsPath)
                {
                    Content = JsonContent.Create(new
                    {
                        coordinates = points.Select(point => new[] { point.Longitude, point.Latitude }),
                        radiuses = points.Select(_ => RoadRoutingConst.SnapRadiusMeters),
                        instructions = false
                    })
                };

                request.Headers.TryAddWithoutValidation("Authorization", _options.ApiKey);

                using var response = await _httpClient.SendAsync(request, _ct);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("Road routing provider returned status code {StatusCode}. Using a straight-line route through {Count} points", (int)response.StatusCode, points.Count);
                    return CreateFallbackRoute(points, IsProviderFailure(response.StatusCode));
                }

                var featureCollection = await response.Content.ReadFromJsonAsync<FeatureCollection>(GeoJsonOptions, _ct);
                var route = ToRoadRoute(featureCollection, points);

                if (route is null)
                {
                    _logger.LogWarning("Road routing provider returned no usable route. Using a straight-line route through {Count} points", points.Count);
                    return CreateFallbackRoute(points, isProviderUnavailable: false);
                }

                _logger.LogInformation("Calculated road route through {Count} points with {GeometryPoints} geometry points and {DistanceKm} km", points.Count, route.Geometry.NumPoints, route.DistanceKm);

                return route;
            }
            catch (OperationCanceledException) when (!_ct.IsCancellationRequested)
            {
                _logger.LogWarning("Road routing provider did not respond within {TimeoutSeconds} seconds. Using a straight-line route through {Count} points", _options.TimeoutSeconds, points.Count);
                return CreateFallbackRoute(points, isProviderUnavailable: true);
            }
            catch (HttpRequestException ex)
            {
                _logger.LogWarning(ex, "Road routing provider could not be reached. Using a straight-line route through {Count} points", points.Count);
                return CreateFallbackRoute(points, isProviderUnavailable: true);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Road routing provider returned an invalid response. Using a straight-line route through {Count} points", points.Count);
                return CreateFallbackRoute(points, isProviderUnavailable: true);
            }
        }

        private static RoadRouteResponse? ToRoadRoute(
            FeatureCollection? featureCollection,
            IReadOnlyList<GeoCoordinate> points)
        {
            var feature = featureCollection?.FirstOrDefault();

            if (feature?.Geometry is not LineString line || line.NumPoints < TripConst.MinRoutePoints)
            {
                return null;
            }

            if (feature.Attributes?.GetOptionalValue("summary") is not IAttributesTable summary
                || summary.GetOptionalValue("distance") is not decimal distanceMeters
                || distanceMeters < 0)
            {
                return null;
            }

            var origin = ToCoordinate(points[0]);
            var destination = ToCoordinate(points[^1]);
            var coordinates = line.Coordinates.ToList();
            var distanceKm = (double)distanceMeters / 1000d;

            if (!coordinates[0].Equals2D(origin))
            {
                distanceKm += HaversineKm(origin, coordinates[0]);
                coordinates.Insert(0, origin);
            }

            if (!coordinates[^1].Equals2D(destination))
            {
                distanceKm += HaversineKm(coordinates[^1], destination);
                coordinates.Add(destination);
            }

            return new RoadRouteResponse
            {
                Geometry = Simplify(new LineString(coordinates.ToArray())),
                DistanceKm = RoundDistanceKm(distanceKm),
                IsFallbackRoute = false
            };
        }

        public RoadRouteResponse GetFallbackRoute(RoadRouteCommand command)
            => CreateFallbackRoute(ToPoints(command), isProviderUnavailable: false);

        private static List<GeoCoordinate> ToPoints(RoadRouteCommand command)
        {
            var points = new List<GeoCoordinate>(command.Waypoints.Count + 2) { command.Origin };
            points.AddRange(command.Waypoints);
            points.Add(command.Destination);

            return points;
        }

        private static bool IsProviderFailure(HttpStatusCode statusCode)
            => statusCode is HttpStatusCode.Unauthorized
                or HttpStatusCode.Forbidden
                or HttpStatusCode.TooManyRequests
                || (int)statusCode >= 500;

        private static RoadRouteResponse CreateFallbackRoute(
            IReadOnlyList<GeoCoordinate> points,
            bool isProviderUnavailable)
        {
            var coordinates = points.Select(ToCoordinate).ToArray();
            var distanceKm = 0d;

            for (var index = 1; index < coordinates.Length; index++)
            {
                distanceKm += HaversineKm(coordinates[index - 1], coordinates[index]);
            }

            return new RoadRouteResponse
            {
                Geometry = new LineString(coordinates) { SRID = GeoConst.SRID },
                DistanceKm = RoundDistanceKm(distanceKm),
                IsFallbackRoute = true,
                IsProviderUnavailable = isProviderUnavailable
            };
        }

        private static LineString Simplify(LineString line)
        {
            var tolerance = RoadRoutingConst.RouteSimplificationToleranceDegrees;
            var simplified = (LineString)DouglasPeuckerSimplifier.Simplify(line, tolerance);

            while (simplified.NumPoints > TripConst.MaxRoutePoints)
            {
                tolerance *= 2;
                simplified = (LineString)DouglasPeuckerSimplifier.Simplify(line, tolerance);
            }

            return new LineString(simplified.Coordinates) { SRID = GeoConst.SRID };
        }

        private static Coordinate ToCoordinate(GeoCoordinate point)
            => new(point.Longitude, point.Latitude);

        private static double HaversineKm(Coordinate from, Coordinate to)
            => GeoDistanceHelper.HaversineKm(from.Y, from.X, to.Y, to.X);

        private static decimal RoundDistanceKm(double distanceKm)
            => decimal.Round(
                (decimal)distanceKm,
                2,
                MidpointRounding.AwayFromZero);

        private static JsonSerializerOptions CreateGeoJsonOptions()
        {
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            options.Converters.Add(new GeoJsonConverterFactory());
            return options;
        }
    }
}
