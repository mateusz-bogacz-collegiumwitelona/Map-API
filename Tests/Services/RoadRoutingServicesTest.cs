using Domain.Const;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetTopologySuite.Geometries;
using Services.Command.RoadRouting;
using Services.Helpers;
using Services.Options;
using Services.Response.Trip;
using Services.Services;
using System.Net;
using System.Text;
using System.Text.Json;
using Tests.Fakes;

namespace Tests.Services
{
    public class RoadRoutingServicesTest
    {
        #region Configuration and Setup
        private const string ApiKey = "test-api-key";

        private static readonly GeoCoordinate Krakow = new() { Latitude = 50.0647, Longitude = 19.945 };
        private static readonly GeoCoordinate Kielce = new() { Latitude = 50.8661, Longitude = 20.6286 };
        private static readonly GeoCoordinate Radom = new() { Latitude = 51.4027, Longitude = 21.1471 };
        private static readonly GeoCoordinate Warsaw = new() { Latitude = 52.2297, Longitude = 21.0122 };

        private const string KrakowWarsawRoute = """
            {
              "type": "FeatureCollection",
              "bbox": [19.945, 50.0647, 21.0122, 52.2297],
              "features": [
                {
                  "bbox": [19.945, 50.0647, 21.0122, 52.2297],
                  "type": "Feature",
                  "properties": {
                    "segments": [ { "distance": 293412.5, "duration": 11000.2 } ],
                    "summary": { "distance": 293412.5, "duration": 11000.2 },
                    "way_points": [0, 3]
                  },
                  "geometry": {
                    "type": "LineString",
                    "coordinates": [[19.945, 50.0647], [20.4, 51.4], [20.9, 51.9], [21.0122, 52.2297]]
                  }
                }
              ],
              "metadata": { "attribution": "openrouteservice.org | OpenStreetMap contributors" }
            }
            """;

        private static RoadRoutingServices CreateSut(
            FakeHttpMessageHandler handler,
            string? apiKey = ApiKey,
            FakeCancellationTokenAccessor? ctAccessor = null,
            TimeSpan? timeout = null)
        {
            var httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri("https://routing.test/openrouteservice/"),
                Timeout = timeout ?? TimeSpan.FromSeconds(5)
            };

            var options = Options.Create(new RoadRoutingOptions
            {
                BaseUrl = "https://routing.test/openrouteservice",
                ApiKey = apiKey,
                TimeoutSeconds = 5
            });

            return new RoadRoutingServices(
                httpClient,
                options,
                NullLogger<RoadRoutingServices>.Instance,
                ctAccessor ?? new FakeCancellationTokenAccessor());
        }

        private static FakeHttpMessageHandler Respond(HttpStatusCode statusCode, string body = "")
            => new(_ => Task.FromResult(new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/geo+json")
            }));

        private static RoadRouteCommand KrakowToWarsaw(params GeoCoordinate[] waypoints)
            => new() { Origin = Krakow, Destination = Warsaw, Waypoints = waypoints };

        private static string RouteWithCoordinates(string coordinates, string distance = "293412.5")
            => $$"""
            {
              "type": "FeatureCollection",
              "features": [
                {
                  "type": "Feature",
                  "properties": { "summary": { "distance": {{distance}} } },
                  "geometry": { "type": "LineString", "coordinates": {{coordinates}} }
                }
              ]
            }
            """;

        private static (double Latitude, double Longitude)[] LatLng(LineString line)
            => line.Coordinates.Select(c => (c.Y, c.X)).ToArray();

        private static decimal StraightLineKm(params GeoCoordinate[] points)
        {
            var distanceKm = 0d;

            for (var index = 1; index < points.Length; index++)
            {
                distanceKm += GeoDistanceHelper.HaversineKm(
                    points[index - 1].Latitude,
                    points[index - 1].Longitude,
                    points[index].Latitude,
                    points[index].Longitude);
            }

            return decimal.Round((decimal)distanceKm, 2, MidpointRounding.AwayFromZero);
        }
        #endregion

        #region GetRoadRouteAsync - provider route
        [Test]
        public async Task GetRoadRouteAsync_WhenProviderReturnsRoute_ShouldReturnRoadGeometryAndDistance()
        {
            // Arrange
            var sut = CreateSut(Respond(HttpStatusCode.OK, KrakowWarsawRoute));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsFalse();
            await Assert.That(result.IsProviderUnavailable).IsFalse();
            await Assert.That(result.DistanceKm).IsEqualTo(293.41m);
            await Assert.That(result.Geometry.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(LatLng(result.Geometry).SequenceEqual(new[]
            {
                (50.0647, 19.945), (51.4, 20.4), (51.9, 20.9), (52.2297, 21.0122)
            })).IsTrue();
        }

        [Test]
        public async Task GetRoadRouteAsync_ShouldSendAllPointsInOrderWithSnapRadiusAndApiKey()
        {
            // Arrange
            var handler = Respond(HttpStatusCode.OK, KrakowWarsawRoute);
            var sut = CreateSut(handler);

            // Act
            await sut.GetRoadRouteAsync(KrakowToWarsaw(Kielce, Radom));

            // Assert
            await Assert.That(handler.SentRequests.Count).IsEqualTo(1);

            var request = handler.SentRequests[0];
            await Assert.That(request.Method).IsEqualTo(HttpMethod.Post);
            await Assert.That(request.RequestUri!.ToString()).IsEqualTo("https://routing.test/openrouteservice/v2/directions/driving-car/geojson");
            await Assert.That(request.Authorization).IsEqualTo(ApiKey);

            using var body = JsonDocument.Parse(request.Body!);
            var coordinates = body.RootElement.GetProperty("coordinates")
                .EnumerateArray()
                .Select(point => (point[0].GetDouble(), point[1].GetDouble()))
                .ToArray();
            var radiuses = body.RootElement.GetProperty("radiuses")
                .EnumerateArray()
                .Select(radius => radius.GetInt32())
                .ToArray();

            await Assert.That(coordinates.SequenceEqual(new[]
            {
                (19.945, 50.0647), (20.6286, 50.8661), (21.1471, 51.4027), (21.0122, 52.2297)
            })).IsTrue();
            await Assert.That(radiuses.SequenceEqual(Enumerable.Repeat(RoadRoutingConst.SnapRadiusMeters, 4))).IsTrue();
            await Assert.That(body.RootElement.GetProperty("instructions").GetBoolean()).IsFalse();
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenRouteIsSnappedAwayFromThePlaces_ShouldConnectItToTheExactPlaces()
        {
            // Arrange
            var snappedRoute = RouteWithCoordinates("[[19.95, 50.07], [20.4, 51.4], [21.0, 52.22]]", "290000");
            var sut = CreateSut(Respond(HttpStatusCode.OK, snappedRoute));
            var snappedStart = new GeoCoordinate { Latitude = 50.07, Longitude = 19.95 };
            var snappedEnd = new GeoCoordinate { Latitude = 52.22, Longitude = 21.0 };

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsFalse();
            await Assert.That(LatLng(result.Geometry).SequenceEqual(new[]
            {
                (50.0647, 19.945), (50.07, 19.95), (51.4, 20.4), (52.22, 21.0), (52.2297, 21.0122)
            })).IsTrue();

            var connectorsKm = GeoDistanceHelper.HaversineKm(Krakow.Latitude, Krakow.Longitude, snappedStart.Latitude, snappedStart.Longitude)
                + GeoDistanceHelper.HaversineKm(snappedEnd.Latitude, snappedEnd.Longitude, Warsaw.Latitude, Warsaw.Longitude);

            await Assert.That(result.DistanceKm).IsEqualTo(decimal.Round((decimal)(290d + connectorsKm), 2, MidpointRounding.AwayFromZero));
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenRouteHasPointsWithinTheSimplificationTolerance_ShouldRemoveThem()
        {
            // Arrange
            var route = RouteWithCoordinates("[[19.945, 50.0647], [20.4786, 51.14725], [21.0122, 52.2297]]");
            var sut = CreateSut(Respond(HttpStatusCode.OK, route));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(LatLng(result.Geometry).SequenceEqual(new[]
            {
                (50.0647, 19.945), (52.2297, 21.0122)
            })).IsTrue();
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenRouteHasMorePointsThanAllowed_ShouldSimplifyItBelowTheLimitAndKeepTheEnds()
        {
            // Arrange
            var pointCount = TripConst.MaxRoutePoints * 2 + 1;
            var zigzag = Enumerable.Range(0, pointCount)
                .Select(index => FormattableString.Invariant($"[{19.945 + index * 0.0001}, {50.0647 + (index % 2 == 0 ? 0 : 0.0005)}]"));
            var route = RouteWithCoordinates($"[{string.Join(", ", zigzag)}]");
            var lastLongitude = 19.945 + (pointCount - 1) * 0.0001;
            var destination = new GeoCoordinate { Latitude = 50.0647, Longitude = lastLongitude };
            var sut = CreateSut(Respond(HttpStatusCode.OK, route));

            // Act
            var result = await sut.GetRoadRouteAsync(new RoadRouteCommand { Origin = Krakow, Destination = destination });

            // Assert
            await Assert.That(result.IsFallbackRoute).IsFalse();
            await Assert.That(result.Geometry.NumPoints).IsLessThanOrEqualTo(TripConst.MaxRoutePoints);
            await Assert.That(result.Geometry.StartPoint.Coordinate.Equals2D(new Coordinate(Krakow.Longitude, Krakow.Latitude))).IsTrue();
            await Assert.That(result.Geometry.EndPoint.Coordinate.Equals2D(new Coordinate(destination.Longitude, destination.Latitude))).IsTrue();
        }
        #endregion

        #region GetRoadRouteAsync - fallback
        [Test]
        [Arguments(null)]
        [Arguments("")]
        [Arguments("   ")]
        public async Task GetRoadRouteAsync_WhenApiKeyIsMissing_ShouldReturnStraightLineWithoutCallingProvider(string? apiKey)
        {
            // Arrange
            var handler = Respond(HttpStatusCode.OK, KrakowWarsawRoute);
            var sut = CreateSut(handler, apiKey);

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsTrue();
            await Assert.That(handler.SentRequests.Count).IsEqualTo(0);
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenFallingBack_ShouldGoThroughAllPointsInOrderAndSumTheLegs()
        {
            // Arrange
            var sut = CreateSut(Respond(HttpStatusCode.OK, KrakowWarsawRoute), apiKey: null);

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw(Kielce, Radom));

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.Geometry.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(LatLng(result.Geometry).SequenceEqual(new[]
            {
                (50.0647, 19.945), (50.8661, 20.6286), (51.4027, 21.1471), (52.2297, 21.0122)
            })).IsTrue();
            await Assert.That(result.DistanceKm).IsEqualTo(StraightLineKm(Krakow, Kielce, Radom, Warsaw));
        }

        [Test]
        [Arguments(HttpStatusCode.BadRequest, false)]
        [Arguments(HttpStatusCode.Unauthorized, true)]
        [Arguments(HttpStatusCode.Forbidden, true)]
        [Arguments(HttpStatusCode.NotFound, false)]
        [Arguments(HttpStatusCode.TooManyRequests, true)]
        [Arguments(HttpStatusCode.InternalServerError, true)]
        [Arguments(HttpStatusCode.ServiceUnavailable, true)]
        public async Task GetRoadRouteAsync_WhenProviderReturnsErrorStatus_ShouldReturnStraightLine(HttpStatusCode statusCode, bool isProviderUnavailable)
        {
            // Arrange
            var body = """{ "error": { "code": 2010, "message": "Could not find routable point." } }""";
            var sut = CreateSut(Respond(statusCode, body));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsEqualTo(isProviderUnavailable);
            await Assert.That(result.DistanceKm).IsEqualTo(StraightLineKm(Krakow, Warsaw));
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenProviderTimesOut_ShouldReturnStraightLine()
        {
            // Arrange
            var handler = new FakeHttpMessageHandler(async cancellationToken =>
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            var sut = CreateSut(handler, timeout: TimeSpan.FromMilliseconds(50));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsTrue();
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenRequestIsCancelled_ShouldThrowInsteadOfFallingBack()
        {
            // Arrange
            using var cancellationTokenSource = new CancellationTokenSource();
            cancellationTokenSource.Cancel();

            var ctAccessor = new FakeCancellationTokenAccessor { Token = cancellationTokenSource.Token };
            var sut = CreateSut(Respond(HttpStatusCode.OK, KrakowWarsawRoute), ctAccessor: ctAccessor);

            // Act & Assert
            await Assert.That(async () =>
            {
                await sut.GetRoadRouteAsync(KrakowToWarsaw());
            }).Throws<OperationCanceledException>();
        }

        [Test]
        public async Task GetRoadRouteAsync_WhenProviderIsUnreachable_ShouldReturnStraightLine()
        {
            // Arrange
            var handler = new FakeHttpMessageHandler(_ => throw new HttpRequestException("Connection refused"));
            var sut = CreateSut(handler);

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsTrue();
        }

        [Test]
        [Arguments("not json")]
        [Arguments("""{ "type": "FeatureCollection", "features": [ { "type": "Feature", "geometry": { "type": "LineString", "coordinates": [[19.945]] } } ] }""")]
        public async Task GetRoadRouteAsync_WhenProviderReturnsInvalidJson_ShouldReturnStraightLine(string body)
        {
            // Arrange
            var sut = CreateSut(Respond(HttpStatusCode.OK, body));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsTrue();
        }

        [Test]
        [Arguments("""{ "type": "FeatureCollection", "features": [] }""")]
        [Arguments("""{ "type": "FeatureCollection", "features": [ { "type": "Feature", "properties": {}, "geometry": { "type": "LineString", "coordinates": [[19.945, 50.0647], [21.0122, 52.2297]] } } ] }""")]
        [Arguments("""{ "type": "FeatureCollection", "features": [ { "type": "Feature", "properties": { "summary": { "distance": 1000 } }, "geometry": { "type": "Point", "coordinates": [19.945, 50.0647] } } ] }""")]
        [Arguments("""{ "type": "FeatureCollection", "features": [ { "type": "Feature", "properties": { "summary": { "distance": -1 } }, "geometry": { "type": "LineString", "coordinates": [[19.945, 50.0647], [21.0122, 52.2297]] } } ] }""")]
        public async Task GetRoadRouteAsync_WhenProviderReturnsNoUsableRoute_ShouldReturnStraightLine(string body)
        {
            // Arrange
            var sut = CreateSut(Respond(HttpStatusCode.OK, body));

            // Act
            var result = await sut.GetRoadRouteAsync(KrakowToWarsaw());

            // Assert
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsFalse();
            await Assert.That(result.DistanceKm).IsEqualTo(StraightLineKm(Krakow, Warsaw));
        }

        [Test]
        public async Task GetFallbackRoute_ShouldGoThroughAllPointsWithoutCallingProvider()
        {
            // Arrange
            var handler = Respond(HttpStatusCode.OK, KrakowWarsawRoute);
            var sut = CreateSut(handler);

            // Act
            var result = sut.GetFallbackRoute(KrakowToWarsaw(Kielce, Radom));

            // Assert
            await Assert.That(handler.SentRequests.Count).IsEqualTo(0);
            await Assert.That(result.IsFallbackRoute).IsTrue();
            await Assert.That(result.IsProviderUnavailable).IsFalse();
            await Assert.That(LatLng(result.Geometry).SequenceEqual(new[]
            {
                (50.0647, 19.945), (50.8661, 20.6286), (51.4027, 21.1471), (52.2297, 21.0122)
            })).IsTrue();
            await Assert.That(result.DistanceKm).IsEqualTo(StraightLineKm(Krakow, Kielce, Radom, Warsaw));
        }
        #endregion
    }
}
