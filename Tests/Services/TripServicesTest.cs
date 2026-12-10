using Domain.Const;
using Domain.Enum;
using Domain.Models;
using Infrastructure;
using Infrastructure.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Npgsql;
using Services.Command.List;
using Services.Command.Place;
using Services.Command.Trip;
using Services.Interfaces;
using Services.Response.RoadRouting;
using Services.Response.Trip;
using Services.Services;
using System.Text.Json;
using Testcontainers.PostgreSql;
using Tests.Fakes;

namespace Tests.Services
{
    public class TripServicesTest
    {
        #region Configuration and Setup
        private AppDbContext _context = null!;
        private static PostgreSqlContainer _dbContainer = null!;
        private static string _connectionString = null!;

        private ITripServices _sut = null!;
        private FakeRoadRoutingServices _roadRouting = null!;
        private string _currentSchema = null!;
        private Country _poland = null!;
        private Country _italy = null!;
        private Place _krakow = null!;
        private Place _rome = null!;
        private Place _warsaw = null!;

        [Before(Class)]
        public static async Task SetupClassAsync()
        {
            _dbContainer = new PostgreSqlBuilder("postgis/postgis:18-3.6")
                .WithDatabase("testdb")
                .WithUsername("testuser")
                .WithPassword("testpassword")
                .WithCommand(
                    "-c", "max_connections=300",
                    "-c", "max_locks_per_transaction=1024",
                    "-c", "shared_buffers=256MB"
                )
                .Build();

            await _dbContainer.StartAsync();

            _connectionString = _dbContainer.GetConnectionString();

            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE EXTENSION IF NOT EXISTS unaccent;";
            await cmd.ExecuteNonQueryAsync();
        }

        [After(Class)]
        public static async Task CleanupClassAsync()
           => await _dbContainer.DisposeAsync();

        [Before(Test)]
        public async Task SetupAsync()
        {
            _currentSchema = "test_schema_" + Guid.NewGuid().ToString("N");

            using (var conn = new NpgsqlConnection(_connectionString))
            {
                await conn.OpenAsync();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = $"CREATE SCHEMA IF NOT EXISTS {_currentSchema};";
                await cmd.ExecuteNonQueryAsync();
            }

            var schemaConnectionString = $"{_connectionString};SearchPath={_currentSchema},public";

            var dbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(schemaConnectionString, options =>
                {
                    options.UseNetTopologySuite();
                    options.MigrationsHistoryTable("__EFMigrationsHistory", _currentSchema);
                })
               .AddInterceptors(new SoftDeleteInterceptor())
               .LogTo(Console.WriteLine, LogLevel.Warning)
               .EnableSensitiveDataLogging()
               .EnableDetailedErrors()
               .Options;

            _context = new AppDbContext(dbOptions);

            var createScript = _context.Database.GenerateCreateScript();
            await _context.Database.ExecuteSqlRawAsync(createScript);

            _poland = CreateCountry("Poland", "PL");
            _italy = CreateCountry("Italy", "IT");

            _krakow = CreatePlace("Kraków", _poland, 19.94, 50.06);
            _rome = CreatePlace("Rzym", _italy, 12.49, 41.90);
            _warsaw = CreatePlace("Warszawa", _poland, 21.01, 52.23);

            _context.Places.AddRange(_krakow, _rome, _warsaw);
            await _context.SaveChangesAsync();

            _roadRouting = new FakeRoadRoutingServices();

            _sut = new TripServices(
                _context,
                new LoggerFactory().CreateLogger<TripServices>(),
                new FakeCancellationTokenAccessor(),
                _roadRouting,
                new ResourceAuthorizationServices(_context));
        }

        [After(Test)]
        public async Task CleanupAsync()
        {
            await _context.DisposeAsync();

            using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"DROP SCHEMA IF EXISTS {_currentSchema} CASCADE;";
            await cmd.ExecuteNonQueryAsync();
        }

        private async Task<User> AddUserAsync(bool isPublic = false)
        {
            var user = new User
            {
                Id = Guid.NewGuid(),
                FirstName = "Jan",
                LastName = "Kowalski",
                IsPublic = isPublic
            };

            _context.Users.Add(user);
            await _context.SaveChangesAsync();

            return user;
        }

        private async Task<Trip> AddTripAsync(
            User user,
            DateTime startDate,
            string title = "Trip",
            string? description = null,
            DateTime? endDate = null)
        {
            var trip = new Trip
            {
                UserId = user.Id,
                Title = title,
                Description = description,
                StartDate = startDate,
                EndDate = endDate
            };

            _context.Trips.Add(trip);
            await _context.SaveChangesAsync();

            return trip;
        }

        private async Task<TripSegment> AddSegmentAsync(
         Trip trip,
         int orderIndex,
         TransportTypeEnum transportType = TransportTypeEnum.Car,
         bool isFallbackRoute = false,
         Coordinate[]? route = null,
         decimal distanceKm = 1096.50m,
         Place? origin = null,
         Place? destination = null)
        {
            var originPlace = origin ?? _krakow;
            var destinationPlace = destination ?? _rome;

            var segment = new TripSegment
            {
                TripId = trip.Id,
                OrderIndex = orderIndex,
                TransportType = transportType,
                OriginPlaceId = originPlace.Id,
                DestinationPlaceId = destinationPlace.Id,
                DistanceKm = distanceKm,
                IsFallbackRoute = isFallbackRoute,
                Geometry = new LineString(route ?? new[]
                {
                originPlace.Location.Coordinate,
                new Coordinate(16.00, 46.00),
                destinationPlace.Location.Coordinate
                })
                { SRID = GeoConst.SRID }
            };

            _context.TripSegments.Add(segment);
            await _context.SaveChangesAsync();

            return segment;
        }

        private async Task<Place> AddPlaceAsync(string name, Country country)
        {
            var place = CreatePlace(name, country, 0, 0);

            _context.Places.Add(place);
            await _context.SaveChangesAsync();

            return place;
        }

        private static Country CreateCountry(string name, string code)
            => new Country
            {
                Name = name,
                Code = code,
                Boundary = new MultiPolygon(new[]
                {
                    new Polygon(new LinearRing(new[]
                    {
                        new Coordinate(0, 0),
                        new Coordinate(0, 1),
                        new Coordinate(1, 1),
                        new Coordinate(0, 0)
                    }))
                })
                { SRID = GeoConst.SRID }
            };

        private static Place CreatePlace(
            string name,
            Country country,
            double longitude,
            double latitude)
            => new Place
            {
                Name = name,
                Country = country,
                IsCatalogPlace = true,
                Location = new Point(longitude, latitude)
                {
                    SRID = GeoConst.SRID
                }
            };

        private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0)
            => new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc);

        private static GeoCoordinate Point(double latitude, double longitude)
            => new GeoCoordinate { Latitude = latitude, Longitude = longitude };
        #endregion

        #region Response content
        [Test]
        public async Task GetTripRoutesAsync_ShouldReturnTripAndSegmentDetails()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1), "Italy");
            trip.EndDate = Utc(2025, 5, 10);
            await AddSegmentAsync(trip, 0, TransportTypeEnum.Plane, isFallbackRoute: true);

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Count).IsEqualTo(1);

            var route = result.Data[0];
            await Assert.That(route.TripId).IsEqualTo(trip.Id);
            await Assert.That(route.Title).IsEqualTo("Italy");
            await Assert.That(route.StartDate).IsEqualTo(Utc(2025, 5, 1));
            await Assert.That(route.EndDate).IsEqualTo(Utc(2025, 5, 10));

            var segment = route.Segments.Single();
            await Assert.That(segment.TransportType).IsEqualTo(TransportTypeEnum.Plane);
            await Assert.That(segment.DistanceKm).IsEqualTo(1096.50m);
            await Assert.That(segment.IsFallbackRoute).IsTrue();
            await Assert.That(segment.OriginName).IsEqualTo("Kraków");
            await Assert.That(segment.DestinationName).IsEqualTo("Rzym");
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldReturnCoordinatesWithLatitudeAndLongitudeInRouteOrder()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0);

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var coordinates = result.Data![0].Segments[0].Coordinates;
            await Assert.That(coordinates.Count).IsEqualTo(3);
            await Assert.That(coordinates[0]).IsEqualTo(Point(50.06, 19.94));
            await Assert.That(coordinates[1]).IsEqualTo(Point(46.00, 16.00));
            await Assert.That(coordinates[2]).IsEqualTo(Point(41.90, 12.49));
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldDropPointsWithinToleranceAndKeepRouteShape()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, route: new[]
            {
                new Coordinate(10.0000, 50.0000),
                new Coordinate(10.1000, 50.0001),
                new Coordinate(10.2000, 50.0000),
                new Coordinate(10.3000, 51.0000),
                new Coordinate(10.4000, 50.0000)
            });

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var coordinates = result.Data![0].Segments[0].Coordinates;
            await Assert.That(coordinates.Count).IsEqualTo(4);
            await Assert.That(coordinates[0]).IsEqualTo(Point(50.0000, 10.0000));
            await Assert.That(coordinates[1]).IsEqualTo(Point(50.0000, 10.2000));
            await Assert.That(coordinates[2]).IsEqualTo(Point(51.0000, 10.3000));
            await Assert.That(coordinates[3]).IsEqualTo(Point(50.0000, 10.4000));
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenWholeRouteIsWithinTolerance_ShouldKeepEndpoints()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, route: new[]
            {
                new Coordinate(10.0000, 50.0000),
                new Coordinate(10.0001, 50.0001),
                new Coordinate(10.0002, 50.0000)
            });

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var coordinates = result.Data![0].Segments[0].Coordinates;
            await Assert.That(coordinates.Count).IsEqualTo(2);
            await Assert.That(coordinates[0]).IsEqualTo(Point(50.0000, 10.0000));
            await Assert.That(coordinates[1]).IsEqualTo(Point(50.0000, 10.0002));
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenRouteReturnsToStartWithinTolerance_ShouldStillReturnRoute()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, route: new[]
            {
                new Coordinate(10.0000, 50.0000),
                new Coordinate(10.0001, 50.0001),
                new Coordinate(10.0000, 50.0000)
            });

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var coordinates = result.Data![0].Segments[0].Coordinates;
            await Assert.That(coordinates.Count).IsGreaterThanOrEqualTo(2);
            await Assert.That(coordinates[0]).IsEqualTo(Point(50.0000, 10.0000));
            await Assert.That(coordinates[^1]).IsEqualTo(Point(50.0000, 10.0000));
        }

        [Test]
        public async Task TripRouteResponse_ShouldSerializeTransportTypeAsText()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, TransportTypeEnum.Plane);

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);
            var json = JsonSerializer.Serialize(result.Data![0].Segments[0], new JsonSerializerOptions(JsonSerializerDefaults.Web));

            // Assert
            await Assert.That(json).Contains("\"transportType\":\"Plane\"");
            await Assert.That(json).Contains("\"coordinates\":[{\"latitude\":50.06,\"longitude\":19.94},{\"latitude\":46,\"longitude\":16},{\"latitude\":41.9,\"longitude\":12.49}]");
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldOrderTripsNewestFirstAndSegmentsByOrderIndex()
        {
            // Arrange
            var user = await AddUserAsync();
            var older = await AddTripAsync(user, Utc(2023, 1, 1), "Older");
            var newer = await AddTripAsync(user, Utc(2025, 1, 1), "Newer");
            await AddSegmentAsync(newer, 2);
            await AddSegmentAsync(newer, 0);
            await AddSegmentAsync(newer, 1);

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var routes = result.Data!;
            await Assert.That(routes.Select(t => t.TripId).SequenceEqual(new[] { newer.Id, older.Id })).IsTrue();
            await Assert.That(routes[0].Segments.Select(s => s.OrderIndex).SequenceEqual(new[] { 0, 1, 2 })).IsTrue();
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenUserHasNoTrips_ShouldReturnEmptyList()
        {
            // Arrange
            var user = await AddUserAsync();

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!).IsEmpty();
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldNotReturnTripsOfOtherUsers()
        {
            // Arrange
            var user = await AddUserAsync();
            var otherUser = await AddUserAsync();
            await AddTripAsync(otherUser, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            await Assert.That(result.Data!).IsEmpty();
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldExcludeSoftDeletedTripsAndSegments()
        {
            // Arrange
            var user = await AddUserAsync();
            var deletedTrip = await AddTripAsync(user, Utc(2025, 1, 1), "Deleted");
            var activeTrip = await AddTripAsync(user, Utc(2024, 1, 1), "Active");
            await AddSegmentAsync(activeTrip, 0);
            var deletedSegment = await AddSegmentAsync(activeTrip, 1);

            _context.Remove(deletedTrip);
            _context.Remove(deletedSegment);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            var trip = result.Data!.Single();
            await Assert.That(trip.TripId).IsEqualTo(activeTrip.Id);
            await Assert.That(trip.Segments.Single().OrderIndex).IsEqualTo(0);
        }
        #endregion

        #region Year filter
        [Test]
        public async Task GetTripRoutesAsync_WhenYearIsNull_ShouldReturnAllYears()
        {
            // Arrange
            var user = await AddUserAsync();
            await AddTripAsync(user, Utc(2023, 6, 1));
            await AddTripAsync(user, Utc(2025, 6, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.Count).IsEqualTo(2);
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenYearIsSet_ShouldReturnOnlyTripsStartedThatYear()
        {
            // Arrange
            var user = await AddUserAsync();
            await AddTripAsync(user, Utc(2024, 12, 31, 23, 59), "Last minute of 2024");
            var first = await AddTripAsync(user, Utc(2025, 1, 1), "First minute of 2025");
            var last = await AddTripAsync(user, Utc(2025, 12, 31, 23, 59), "Last minute of 2025");
            await AddTripAsync(user, Utc(2026, 1, 1), "First minute of 2026");

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id, year: 2025);

            // Assert
            await Assert.That(result.Data!.Select(t => t.TripId).SequenceEqual(new[] { last.Id, first.Id })).IsTrue();
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenTripEndsInNextYear_ShouldMatchOnlyStartYear()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2024, 12, 20));
            trip.EndDate = Utc(2025, 1, 5);
            await _context.SaveChangesAsync();

            // Act
            var startYear = await _sut.GetTripRoutesAsync(user.Id, year: 2024);
            var endYear = await _sut.GetTripRoutesAsync(user.Id, year: 2025);

            // Assert
            await Assert.That(startYear.Data!.Count).IsEqualTo(1);
            await Assert.That(endYear.Data!).IsEmpty();
        }

        [Test]
        [Arguments(0)]
        [Arguments(-1)]
        [Arguments(99999)]
        public async Task GetTripRoutesAsync_WhenYearIsOutOfRange_ShouldReturnEmptyList(int year)
        {
            // Arrange
            var user = await AddUserAsync();
            await AddTripAsync(user, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id, year: year);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!).IsEmpty();
        }
        #endregion

        #region Privacy
        [Test]
        public async Task GetTripRoutesAsync_WhenTargetIsNull_ShouldReturnRoutesOfCurrentUser()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(user.Id, targetUserId: null);

            // Assert
            await Assert.That(result.Data!.Single().TripId).IsEqualTo(trip.Id);
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenOwnerHasPrivateProfile_ShouldReturnRoutes()
        {
            // Arrange
            var owner = await AddUserAsync(isPublic: false);
            await AddTripAsync(owner, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(owner.Id, owner.Id);

            // Assert
            await Assert.That(result.Data!.Count).IsEqualTo(1);
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenTargetProfileIsPublic_ShouldReturnRoutes()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            var trip = await AddTripAsync(target, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.Data!.Single().TripId).IsEqualTo(trip.Id);
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenTargetProfileIsPrivate_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: false);
            await AddTripAsync(target, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTripRoutesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenTargetDoesNotExist_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var targetId = Guid.NewGuid();

            // Act
            var result = await _sut.GetTripRoutesAsync(requester.Id, targetId);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetTripRoutesAsync_WhenTargetAccountIsDeleted_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            await AddTripAsync(target, Utc(2025, 1, 1));

            _context.Remove(target);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetTripRoutesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }
        #endregion

        #region GetUserTripsAsync
        [Test]
        public async Task GetUserTripsAsync_ShouldReturnAggregatedTripSummary()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(
                user,
                Utc(2025, 5, 1),
                title: "Eurotrip",
                description: "Short description",
                endDate: Utc(2025, 5, 12));

            await AddSegmentAsync(trip, 0, TransportTypeEnum.Plane, distanceKm: 1200.50m);
            await AddSegmentAsync(trip, 1, TransportTypeEnum.Train, distanceKm: 300.25m);
            await AddSegmentAsync(trip, 2, TransportTypeEnum.Plane, distanceKm: 850.00m);

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.TotalCount).IsEqualTo(1);

            var item = result.Data.Items.Single();
            await Assert.That(item.Id).IsEqualTo(trip.Id);
            await Assert.That(item.Title).IsEqualTo("Eurotrip");
            await Assert.That(item.Description).IsEqualTo("Short description");
            await Assert.That(item.StartDate).IsEqualTo(Utc(2025, 5, 1));
            await Assert.That(item.EndDate).IsEqualTo(Utc(2025, 5, 12));
            await Assert.That(item.TotalDistance).IsEqualTo(2350.75m);
            await Assert.That(item.TransportTypes.Count).IsEqualTo(2);
            await Assert.That(item.TransportTypes).Contains(TransportTypeEnum.Plane);
            await Assert.That(item.TransportTypes).Contains(TransportTypeEnum.Train);
        }

        [Test]
        public async Task GetUserTripsAsync_WhenTripHasNoSegments_ShouldReturnZeroDistanceAndEmptyTransportTypes()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 6, 1), "Planned Trip");

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);

            // Assert
            var item = result.Data!.Items.Single();
            await Assert.That(item.Id).IsEqualTo(trip.Id);
            await Assert.That(item.TotalDistance).IsEqualTo(0m);
            await Assert.That(item.TransportTypes).IsEmpty();
        }

        [Test]
        public async Task GetUserTripsAsync_WhenDescriptionExceeds100Characters_ShouldTruncateWithEllipsis()
        {
            // Arrange
            var user = await AddUserAsync();
            var exact100 = new string('a', 100);
            var over100 = new string('b', 105);

            var exactTrip = await AddTripAsync(user, Utc(2025, 5, 1), "Exact", description: exact100);
            var longTrip = await AddTripAsync(user, Utc(2025, 5, 2), "Long", description: over100);

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);

            // Assert
            var items = result.Data!.Items;
            var longItem = items.Single(x => x.Id == longTrip.Id);
            var exactItem = items.Single(x => x.Id == exactTrip.Id);

            await Assert.That(exactItem.Description).IsEqualTo(exact100);
            await Assert.That(longItem.Description).IsEqualTo(new string('b', 100) + "...");
        }

        [Test]
        public async Task GetUserTripsAsync_ShouldExcludeOtherUsersAndSoftDeletedTripsAndSegments()
        {
            // Arrange
            var user = await AddUserAsync();
            var otherUser = await AddUserAsync();

            await AddTripAsync(otherUser, Utc(2025, 7, 1), "Other User Trip");
            var deletedTrip = await AddTripAsync(user, Utc(2025, 6, 1), "Deleted Trip");
            var activeTrip = await AddTripAsync(user, Utc(2025, 5, 1), "Active Trip");

            await AddSegmentAsync(activeTrip, 0, TransportTypeEnum.Car, distanceKm: 250m);
            var deletedSegment = await AddSegmentAsync(activeTrip, 1, TransportTypeEnum.Plane, distanceKm: 900m);

            _context.Remove(deletedTrip);
            _context.Remove(deletedSegment);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);

            // Assert
            await Assert.That(result.Data!.TotalCount).IsEqualTo(1);
            var item = result.Data.Items.Single();
            await Assert.That(item.Id).IsEqualTo(activeTrip.Id);
            await Assert.That(item.TotalDistance).IsEqualTo(250m);
            await Assert.That(item.TransportTypes.Single()).IsEqualTo(TransportTypeEnum.Car);
        }

        [Test]
        public async Task GetUserTripsAsync_ShouldOrderByStartDateDescendingByDefault()
        {
            // Arrange
            var user = await AddUserAsync();
            var oldest = await AddTripAsync(user, Utc(2023, 1, 1), "Oldest");
            var middle = await AddTripAsync(user, Utc(2024, 1, 1), "Middle");
            var newest = await AddTripAsync(user, Utc(2025, 1, 1), "Newest");

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);

            // Assert
            var ids = result.Data!.Items.Select(x => x.Id).ToList();
            await Assert.That(ids.SequenceEqual(new[] { newest.Id, middle.Id, oldest.Id })).IsTrue();
        }

        [Test]
        public async Task GetUserTripsAsync_WhenSortDescendingIsFalse_ShouldOrderChronologicallyAscending()
        {
            // Arrange
            var user = await AddUserAsync();
            var oldest = await AddTripAsync(user, Utc(2023, 1, 1), "Oldest");
            var newest = await AddTripAsync(user, Utc(2025, 1, 1), "Newest");

            var command = new BasicListCommand
            {
                SortBy = "startDate",
                SortDescending = false
            };

            // Act
            var result = await _sut.GetUserTripsAsync(command, user.Id);

            // Assert
            var ids = result.Data!.Items.Select(x => x.Id).ToList();
            await Assert.That(ids.SequenceEqual(new[] { oldest.Id, newest.Id })).IsTrue();
        }

        [Test]
        public async Task GetUserTripsAsync_ShouldPaginateWithoutDuplicatesAcrossPagesEvenWithIdenticalStartDates()
        {
            // Arrange
            var user = await AddUserAsync();
            var sameDate = Utc(2025, 5, 1);
            var createdIds = new List<Guid>();

            for (int i = 0; i < 5; i++)
            {
                var trip = await AddTripAsync(user, sameDate, $"Trip {i}");
                createdIds.Add(trip.Id);
            }

            // Act
            var page1 = await _sut.GetUserTripsAsync(new BasicListCommand { PageNumber = 1, PageSize = 2 }, user.Id);
            var page2 = await _sut.GetUserTripsAsync(new BasicListCommand { PageNumber = 2, PageSize = 2 }, user.Id);
            var page3 = await _sut.GetUserTripsAsync(new BasicListCommand { PageNumber = 3, PageSize = 2 }, user.Id);
            var page4 = await _sut.GetUserTripsAsync(new BasicListCommand { PageNumber = 4, PageSize = 2 }, user.Id);

            // Assert
            await Assert.That(page1.Data!.TotalCount).IsEqualTo(5);
            await Assert.That(page1.Data.TotalPages).IsEqualTo(3);
            await Assert.That(page1.Data.HasPreviousPage).IsFalse();
            await Assert.That(page1.Data.HasNextPage).IsTrue();

            await Assert.That(page2.Data!.HasPreviousPage).IsTrue();
            await Assert.That(page2.Data.HasNextPage).IsTrue();

            await Assert.That(page3.Data!.Items.Count).IsEqualTo(1);
            await Assert.That(page3.Data.HasNextPage).IsFalse();

            await Assert.That(page4.Data!.PageNumber).IsEqualTo(3);
            await Assert.That(page4.Data.Items.Single().Id).IsEqualTo(page3.Data.Items.Single().Id);
            await Assert.That(page4.Data.HasNextPage).IsFalse();

            var allReturnedIds = page1.Data.Items
                .Concat(page2.Data.Items)
                .Concat(page3.Data.Items)
                .Select(x => x.Id)
                .ToList();

            await Assert.That(allReturnedIds.Count).IsEqualTo(5);
            await Assert.That(allReturnedIds.Distinct().Count()).IsEqualTo(5);
            await Assert.That(allReturnedIds.OrderBy(x => x).SequenceEqual(createdIds.OrderBy(x => x))).IsTrue();
        }

        [Test]
        public async Task GetUserTripsAsync_ShouldSearchCaseAndAccentInsensitivelyInTitleAndDescription()
        {
            // Arrange
            var user = await AddUserAsync();
            var matchingByTitle = await AddTripAsync(user, Utc(2025, 5, 1), "Podróż do Krakowa");
            var matchingByDescription = await AddTripAsync(user, Utc(2025, 5, 2), "Wakacje", description: "Zwiedzanie Łodzi i okolic");
            await AddTripAsync(user, Utc(2025, 5, 3), "Wyprawa do Rzymu", description: "Koloseum");

            // Act
            var titleSearch = await _sut.GetUserTripsAsync(new BasicListCommand { SearchTerm = "podroz krakow" }, user.Id);
            var descriptionSearch = await _sut.GetUserTripsAsync(new BasicListCommand { SearchTerm = "lodz" }, user.Id);

            // Assert
            await Assert.That(titleSearch.Data!.Items.Single().Id).IsEqualTo(matchingByTitle.Id);
            await Assert.That(descriptionSearch.Data!.Items.Single().Id).IsEqualTo(matchingByDescription.Id);
        }

        [Test]
        public async Task GetUserTripsAsync_WhenUserHasNoTrips_ShouldReturnEmptyPagedResult()
        {
            // Arrange
            var user = await AddUserAsync();

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand { PageNumber = 1, PageSize = 10 }, user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Items).IsEmpty();
            await Assert.That(result.Data.TotalCount).IsEqualTo(0);
            await Assert.That(result.Data.TotalPages).IsEqualTo(0);
            await Assert.That(result.Data.HasNextPage).IsFalse();
            await Assert.That(result.Data.HasPreviousPage).IsFalse();
        }

        [Test]
        public async Task TripSummaryResponse_ShouldSerializeTransportTypesAsText()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, TransportTypeEnum.Car);
            await AddSegmentAsync(trip, 1, TransportTypeEnum.Plane);

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), user.Id);
            var json = JsonSerializer.Serialize(result.Data!.Items.Single(), JsonSerializerOptions.Web);

            // Assert
            await Assert.That(json).Contains("\"transportTypes\":[\"Car\",\"Plane\"]");
        }

        [Test]
        public async Task GetUserTripsAsync_WhenOwnerProfileIsPrivate_ShouldReturnOwnTrips()
        {
            // Arrange
            var owner = await AddUserAsync(isPublic: false);
            var trip = await AddTripAsync(owner, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), owner.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Items.Single().Id).IsEqualTo(trip.Id);
        }

        [Test]
        public async Task GetUserTripsAsync_WhenTargetProfileIsPublic_ShouldReturnOnlyTargetTrips()
        {
            // Arrange
            var requester = await AddUserAsync(isPublic: false);
            var target = await AddUserAsync(isPublic: true);
            var targetTrip = await AddTripAsync(target, Utc(2025, 1, 1), "Target trip");
            await AddTripAsync(requester, Utc(2024, 1, 1), "Requester trip");
            await AddTripAsync(await AddUserAsync(isPublic: false), Utc(2023, 1, 1), "Third party trip");

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), requester.Id, target.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.TotalCount).IsEqualTo(1);
            await Assert.That(result.Data.Items.Single().Id).IsEqualTo(targetTrip.Id);
        }

        [Test]
        public async Task GetUserTripsAsync_WhenTargetProfileIsPrivate_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync(isPublic: false);
            var target = await AddUserAsync(isPublic: false);
            await AddTripAsync(target, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetUserTripsAsync_WhenTargetDoesNotExist_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync(isPublic: true);
            var missingId = Guid.NewGuid();

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), requester.Id, missingId);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetUserTripsAsync_WhenTargetAccountIsDeleted_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync(isPublic: false);
            var target = await AddUserAsync(isPublic: true);
            await AddTripAsync(target, Utc(2025, 1, 1));

            _context.Remove(target);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetUserTripsAsync(new BasicListCommand(), requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
        }
        #endregion

        #region Visited countries
        [Test]
        public async Task GetVisitedCountriesAsync_ShouldGroupPlacesAndTripsByCountryOrderedByName()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1), "Italy trip");
            await AddSegmentAsync(trip, 0);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            var countries = result.Data!;
            await Assert.That(countries.Select(c => c.CountryCode).SequenceEqual(new[] { "IT", "PL" })).IsTrue();

            var italy = countries[0];
            await Assert.That(italy.CountryName).IsEqualTo("Italy");
            await Assert.That(italy.PlaceNames.SequenceEqual(new[] { "Rzym" })).IsTrue();
            await Assert.That(italy.Trips.Single().TripId).IsEqualTo(trip.Id);
            await Assert.That(italy.Trips.Single().Title).IsEqualTo("Italy trip");
            await Assert.That(italy.Trips.Single().StartDate).IsEqualTo(Utc(2025, 5, 1));

            await Assert.That(countries[1].PlaceNames.SequenceEqual(new[] { "Kraków" })).IsTrue();
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenCountryIsVisitedByManyTrips_ShouldMergeTripsAndPlaces()
        {
            // Arrange
            var user = await AddUserAsync();
            var warsaw = await AddPlaceAsync("Warszawa", _poland);
            var older = await AddTripAsync(user, Utc(2023, 1, 1), "Older");
            var newer = await AddTripAsync(user, Utc(2025, 1, 1), "Newer");
            await AddSegmentAsync(older, 0, isFallbackRoute: true, origin: warsaw, destination: _krakow);
            await AddSegmentAsync(newer, 0, isFallbackRoute: true, origin: _krakow, destination: warsaw);
            await AddSegmentAsync(newer, 1, isFallbackRoute: true, origin: warsaw, destination: _krakow);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id);

            // Assert
            var poland = result.Data!.Single();
            await Assert.That(poland.PlaceNames.SequenceEqual(new[] { "Kraków", "Warszawa" })).IsTrue();
            await Assert.That(poland.Trips.Select(t => t.TripId).SequenceEqual(new[] { newer.Id, older.Id })).IsTrue();
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenYearIsSet_ShouldReturnOnlyCountriesAndPlacesOfTripsStartedThatYear()
        {
            // Arrange
            var user = await AddUserAsync();
            var warsaw = await AddPlaceAsync("Warszawa", _poland);
            var trip2024 = await AddTripAsync(user, Utc(2024, 12, 31, 23, 59));
            var trip2025 = await AddTripAsync(user, Utc(2025, 1, 1));
            await AddSegmentAsync(trip2024, 0, isFallbackRoute: true);
            await AddSegmentAsync(trip2025, 0, isFallbackRoute: true, origin: warsaw, destination: warsaw);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id, year: 2025);

            // Assert
            var poland = result.Data!.Single();
            await Assert.That(poland.CountryCode).IsEqualTo("PL");
            await Assert.That(poland.PlaceNames.SequenceEqual(new[] { "Warszawa" })).IsTrue();
            await Assert.That(poland.Trips.Single().TripId).IsEqualTo(trip2025.Id);
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenNoTripsInYear_ShouldReturnEmptyList()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id, year: 2020);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!).IsEmpty();
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenUserHasNoVisits_ShouldReturnEmptyList()
        {
            // Arrange
            var user = await AddUserAsync();

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!).IsEmpty();
        }

        [Test]
        public async Task GetVisitedCountriesAsync_ShouldNotReturnCountriesOfOtherUsers()
        {
            // Arrange
            var user = await AddUserAsync();
            var otherUser = await AddUserAsync();
            var trip = await AddTripAsync(otherUser, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id);

            // Assert
            await Assert.That(result.Data!).IsEmpty();
        }

        [Test]
        public async Task GetVisitedCountriesAsync_ShouldExcludeSoftDeletedTripsAndSegments()
        {
            // Arrange
            var user = await AddUserAsync();
            var warsaw = await AddPlaceAsync("Warszawa", _poland);
            var deletedTrip = await AddTripAsync(user, Utc(2025, 1, 1));
            var activeTrip = await AddTripAsync(user, Utc(2024, 1, 1));
            await AddSegmentAsync(deletedTrip, 0);
            await AddSegmentAsync(activeTrip, 0, origin: _krakow, destination: _krakow);
            var deletedSegment = await AddSegmentAsync(activeTrip, 1, origin: warsaw, destination: warsaw);

            _context.Remove(deletedTrip);
            _context.Remove(deletedSegment);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetVisitedCountriesAsync(user.Id);

            // Assert
            var poland = result.Data!.Single();
            await Assert.That(poland.CountryCode).IsEqualTo("PL");
            await Assert.That(poland.PlaceNames.SequenceEqual(new[] { "Kraków" })).IsTrue();
            await Assert.That(poland.Trips.Single().TripId).IsEqualTo(activeTrip.Id);
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenOwnerHasPrivateProfile_ShouldReturnCountries()
        {
            // Arrange
            var owner = await AddUserAsync(isPublic: false);
            var trip = await AddTripAsync(owner, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0, origin: _krakow, destination: _krakow);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(owner.Id, owner.Id);

            // Assert
            await Assert.That(result.Data!.Single().CountryCode).IsEqualTo("PL");
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenTargetProfileIsPublic_ShouldReturnCountries()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            var trip = await AddTripAsync(target, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0, origin: _krakow, destination: _krakow);

            // Act
            var result = await _sut.GetVisitedCountriesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.Data!.Single().CountryCode).IsEqualTo("PL");
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenTargetProfileIsPrivate_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: false);
            await AddTripAsync(target, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetVisitedCountriesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenTargetDoesNotExist_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var targetId = Guid.NewGuid();

            // Act
            var result = await _sut.GetVisitedCountriesAsync(requester.Id, targetId);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetVisitedCountriesAsync_WhenTargetAccountIsDeleted_ShouldThrowNotFoundException()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            await AddTripAsync(target, Utc(2025, 1, 1));

            _context.Remove(target);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetVisitedCountriesAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }
        #endregion

        #region Trip management
        private ITripServices CreateManagementService()
        {
            return new TripServices(
                _context,
                new LoggerFactory().CreateLogger<TripServices>(),
                new FakeCancellationTokenAccessor(),
                _roadRouting,
                new ResourceAuthorizationServices(_context));
        }

        private async Task SetDistinctCountryBoundariesAsync()
        {
            _poland.Boundary = CreateCountryBoundary(15, 45, 25, 55);
            _italy.Boundary = CreateCountryBoundary(5, 35, 20, 48);

            await _context.SaveChangesAsync();
        }

        private static MultiPolygon CreateCountryBoundary(
            double minLongitude,
            double minLatitude,
            double maxLongitude,
            double maxLatitude)
        {
            var ring = new LinearRing(new[]
            {
                new Coordinate(minLongitude, minLatitude),
                new Coordinate(minLongitude, maxLatitude),
                new Coordinate(maxLongitude, maxLatitude),
                new Coordinate(maxLongitude, minLatitude),
                new Coordinate(minLongitude, minLatitude)
            });

            return new MultiPolygon(new[] { new Polygon(ring) })
            {
                SRID = GeoConst.SRID
            };
        }

        private TripPointCommand CreateTripPoint(
            string name,
            double latitude,
            double longitude)
        {
            var placeId = name switch
            {
                "Kraków" or "Krakow" => _krakow.Id,
                "Rzym" or "Rome" => _rome.Id,
                "Warszawa" => _warsaw.Id,
                _ => Guid.NewGuid()
            };

            return new TripPointCommand
            {
                PlaceId = placeId
            };
        }

        private static TripSegmentCommand CreateTripSegment(
            TripPointCommand origin,
            TripPointCommand destination,
            TransportTypeEnum transportType = TransportTypeEnum.Car,
            IReadOnlyList<RoutePointCommand>? waypoints = null)
        {
            return new TripSegmentCommand
            {
                Origin = origin,
                Destination = destination,
                TransportType = transportType,
                Waypoints = waypoints
            };
        }

        private static RoutePointCommand Waypoint(double latitude, double longitude)
            => new() { Latitude = latitude, Longitude = longitude };

        private static RoadRouteResponse RoadRoute(decimal distanceKm, params (double Longitude, double Latitude)[] points)
            => new()
            {
                Geometry = new LineString(points
                    .Select(point => new Coordinate(point.Longitude, point.Latitude))
                    .ToArray())
                { SRID = GeoConst.SRID },
                DistanceKm = distanceKm,
                IsFallbackRoute = false
            };

        private UpsertTripCommand CreateCarTripCommand(
            string title,
            IReadOnlyList<RoutePointCommand>? waypoints)
            => CreateUpsertTripCommand(
                title,
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Warszawa", 52.2297, 21.0122),
                        TransportTypeEnum.Car,
                        waypoints)
                });

        private UpsertTripCommand CreateThreeCarSegmentsCommand()
            => CreateUpsertTripCommand(
                "Trzy odcinki",
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Warszawa", 52.2297, 21.0122)),
                    CreateTripSegment(
                        CreateTripPoint("Warszawa", 52.2297, 21.0122),
                        CreateTripPoint("Rzym", 41.9028, 12.4964)),
                    CreateTripSegment(
                        CreateTripPoint("Rzym", 41.9028, 12.4964),
                        CreateTripPoint("Kraków", 50.0647, 19.945))
                });

        private static UpsertTripCommand CreateUpsertTripCommand(
        string title,
        string? description,
        DateTime startDate,
        DateTime? endDate,
        IReadOnlyList<TripSegmentCommand> segments)
        {
            return new UpsertTripCommand
            {
                Title = title,
                Description = description,
                StartDate = startDate,
                EndDate = endDate,
                Segments = segments
            };
        }

        [Test]
        public async Task CreateTripAsync_ShouldPersistSegmentsInOrder()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var command = CreateUpsertTripCommand(
                "Podróż",
                "Opis",
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Rzym", 41.9028, 12.4964),
                        TransportTypeEnum.Train),
                    CreateTripSegment(
                        CreateTripPoint("Rzym", 41.9028, 12.4964),
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        TransportTypeEnum.Car)
                });

            var service = CreateManagementService();

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(result.Data!.Segments.Count).IsEqualTo(2);
            await Assert.That(result.Data.Segments[0].OrderIndex).IsEqualTo(0);
            await Assert.That(result.Data.Segments[1].OrderIndex).IsEqualTo(1);
            await Assert.That(result.Data.Segments[0].TransportType)
                .IsEqualTo(TransportTypeEnum.Train);

            var segments = await _context.TripSegments
                .AsNoTracking()
                .Where(segment => segment.TripId == result.Data.Id)
                .OrderBy(segment => segment.OrderIndex)
                .ToListAsync();

            await Assert.That(segments.Count).IsEqualTo(2);
            var placesCount = await _context.Places.CountAsync();
            await Assert.That(placesCount).IsEqualTo(3);
            await Assert.That(segments[0].Geometry.Coordinates.Length).IsEqualTo(2);
            await Assert.That(segments[0].Geometry.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(segments[0].DistanceKm).IsGreaterThan(0m);

            var visitedCountries = await service.GetVisitedCountriesAsync(user.Id);

            await Assert.That(visitedCountries.Data!.Select(country => country.CountryCode).SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }

        [Test]
        public async Task GetTripDetailsAsync_ShouldReturnOrderedTripDetails()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var trip = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Podróż",
                    "Opis",
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Rzym", 41.9028, 12.4964),
                            TransportTypeEnum.Train),
                        CreateTripSegment(
                            CreateTripPoint("Rzym", 41.9028, 12.4964),
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            TransportTypeEnum.Car)
                    }));

            // Act
            var result = await service.GetTripDetailsAsync(user.Id, trip.Data!.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Title).IsEqualTo("Podróż");
            await Assert.That(result.Data.Description).IsEqualTo("Opis");
            await Assert.That(result.Data.Segments.Count).IsEqualTo(2);
            await Assert.That(result.Data.Segments[0].OrderIndex).IsEqualTo(0);
            await Assert.That(result.Data.Segments[0].Origin.Name).IsEqualTo("Kraków");
            await Assert.That(result.Data.Segments[0].Destination.Name).IsEqualTo("Rzym");
            await Assert.That(result.Data.Segments[1].OrderIndex).IsEqualTo(1);
        }

        [Test]
        public async Task UpdateTripAsync_ShouldSoftDeletePreviousSegmentsAndReplaceThem()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var created = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Stara nazwa",
                    null,
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Rzym", 41.9028, 12.4964))
                    }));

            var command = CreateUpsertTripCommand(
                "Nowa nazwa",
                "Zaktualizowany opis",
                Utc(2026, 7, 1),
                Utc(2026, 7, 10),
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Warszawa", 52.2297, 21.0122))
                });

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                created.Data!.Id,
                command);

            // Assert
            await Assert.That(result.Data!.Title).IsEqualTo("Nowa nazwa");
            await Assert.That(result.Data.StartDate).IsEqualTo(Utc(2026, 7, 1));
            await Assert.That(result.Data.EndDate).IsEqualTo(Utc(2026, 7, 10));

            var segments = await _context.TripSegments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(segment => segment.TripId == created.Data.Id)
                .ToListAsync();

            await Assert.That(segments.Count).IsEqualTo(2);
            await Assert.That(segments.Count(segment => segment.IsDeleted)).IsEqualTo(1);

            var visitedCountries = await service.GetVisitedCountriesAsync(user.Id);

            await Assert.That(visitedCountries.Data!.Single().CountryCode).IsEqualTo("PL");
        }

        [Test]
        public async Task DeleteTripAsync_ShouldSoftDeleteTripAndSegments()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var tripToDelete = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Do usunięcia",
                    null,
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Rzym", 41.9028, 12.4964))
                    }));

            var remainingTrip = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Pozostaje",
                    null,
                    Utc(2025, 8, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Warszawa", 52.2297, 21.0122))
                    }));

            // Act
            var result = await service.DeleteTripAsync(user.Id, tripToDelete.Data!.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);

            var deletedTrip = await _context.Trips
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(trip => trip.Id == tripToDelete.Data.Id);

            await Assert.That(deletedTrip.IsDeleted).IsTrue();

            var deletedSegments = await _context.TripSegments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(segment => segment.TripId == tripToDelete.Data.Id)
                .ToListAsync();

            await Assert.That(deletedSegments.All(segment => segment.IsDeleted)).IsTrue();

            var remainingCountries = await service.GetVisitedCountriesAsync(user.Id);

            await Assert.That(remainingCountries.Data!.Single().CountryCode).IsEqualTo("PL");
            await Assert.That(remainingCountries.Data!.Single().Trips.Single().TripId)
                .IsEqualTo(remainingTrip.Data!.Id);
        }

        [Test]
        public async Task TripManagementAsync_WhenUserDoesNotOwnTrip_ShouldRejectMutationsAndHideDetails()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var owner = await AddUserAsync();
            var otherUser = await AddUserAsync();
            var service = CreateManagementService();

            var trip = await service.CreateTripAsync(
                owner.Id,
                CreateUpsertTripCommand(
                    "Prywatna podróż",
                    null,
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Rzym", 41.9028, 12.4964))
                    }));

            var tripId = trip.Data!.Id;

            var updateCommand = CreateUpsertTripCommand(
                "Zmiana",
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Warszawa", 52.2297, 21.0122))
                });

            // Act
            var updateResult = await service.UpdateTripAsync(
                otherUser.Id,
                tripId,
                updateCommand);

            var detailsResult = await service.GetTripDetailsAsync(
                otherUser.Id,
                tripId);

            var deleteResult = await service.DeleteTripAsync(
                otherUser.Id,
                tripId);

            // Assert
            await Assert.That(updateResult.IsSuccess).IsFalse();
            await Assert.That(updateResult.StatusCode)
                .IsEqualTo(StatusCodes.Status403Forbidden);
            await Assert.That(updateResult.ErrorCode)
                .IsEqualTo(ErrorCodes.AccessDenied);

            await Assert.That(detailsResult.IsSuccess).IsFalse();
            await Assert.That(detailsResult.StatusCode)
                .IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(detailsResult.ErrorCode)
                .IsEqualTo(ErrorCodes.NotFound);

            await Assert.That(deleteResult.IsSuccess).IsFalse();
            await Assert.That(deleteResult.StatusCode)
                .IsEqualTo(StatusCodes.Status403Forbidden);
            await Assert.That(deleteResult.ErrorCode)
                .IsEqualTo(ErrorCodes.AccessDenied);

            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(1);

            var storedTrip = await _context.Trips
                .AsNoTracking()
                .SingleAsync(item => item.Id == tripId);

            await Assert.That(storedTrip.Title).IsEqualTo("Prywatna podróż");
            await Assert.That(storedTrip.IsDeleted).IsFalse();
        }

        [Test]
        public async Task GetTripDetailsAsync_WhenOwnerProfileIsPublic_ShouldReturnDetails()
        {
            // Arrange
            var owner = await AddUserAsync(isPublic: true);
            var viewer = await AddUserAsync(isPublic: false);
            var trip = await AddTripAsync(owner, Utc(2025, 6, 1), "Publiczna podróż");

            // Act
            var result = await _sut.GetTripDetailsAsync(viewer.Id, trip.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Id).IsEqualTo(trip.Id);
            await Assert.That(result.Data.Title).IsEqualTo("Publiczna podróż");
        }

        [Test]
        public async Task CreateTripAsync_WhenPointHasNoCountry_ShouldReturnFailureAndRollbackAllWrites()
        {
            // Arrange
            var user = await AddUserAsync();
            var service = CreateManagementService();

            var command = CreateUpsertTripCommand(
                "Niepoprawny punkt",
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Punkt w kraju", 0.75, 0.25),
                        CreateTripPoint("Punkt poza krajami", 10, 10))
                });

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode)
                .IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.TripPointInvalid);

            var trips = await _context.Trips
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(trip => trip.UserId == user.Id)
                .ToListAsync();

            var segments = await _context.TripSegments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .ToListAsync();

            var places = await _context.Places
                .AsNoTracking()
                .ToListAsync();

            await Assert.That(trips).IsEmpty();
            await Assert.That(segments).IsEmpty();
            await Assert.That(places.Count).IsEqualTo(3);
            await Assert.That(_roadRouting.Commands).IsEmpty();
        }

        [Test]
        public async Task UpdateTripAsync_WhenPointHasNoCountry_ShouldReturnFailureAndRollbackPreviousChanges()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var trip = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Nazwa przed zmianą",
                    null,
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                        CreateTripSegment(
                            CreateTripPoint("Kraków", 50.0647, 19.945),
                            CreateTripPoint("Rzym", 41.9028, 12.4964))
                    }));

            var tripId = trip.Data!.Id;

            var updateCommand = CreateUpsertTripCommand(
                "Nazwa po zmianie",
                null,
                Utc(2026, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Punkt poza krajami", 10, 10))
                });

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                tripId,
                updateCommand);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode)
                .IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode)
                .IsEqualTo(ErrorCodes.TripPointInvalid);

            var storedTrip = await _context.Trips
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(item => item.Id == tripId);

            var activeSegments = await _context.TripSegments
                .AsNoTracking()
                .Where(segment => segment.TripId == tripId)
                .ToListAsync();

            await Assert.That(storedTrip.Title).IsEqualTo("Nazwa przed zmianą");
            await Assert.That(storedTrip.IsDeleted).IsFalse();
            await Assert.That(activeSegments.Count).IsEqualTo(1);
        }

        [Test]
        public async Task UpdateTripAsync_WhenSegmentIsUnchanged_ShouldPreserveIdAndSavedRoute()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var created = await service.CreateTripAsync(
                user.Id,
                CreateUpsertTripCommand(
                    "Pierwotna nazwa",
                    null,
                    Utc(2025, 6, 1),
                    null,
                    new[]
                    {
                CreateTripSegment(
                    CreateTripPoint("Kraków", 50.0647, 19.945),
                    CreateTripPoint("Rzym", 41.9028, 12.4964),
                    TransportTypeEnum.Train)
                    }));

            var segmentId = created.Data!.Segments.Single().SegmentId;

            var savedRoute = new LineString(
                new[]
                {
            _krakow.Location.Coordinate,
            new Coordinate(16.00, 48.00),
            _rome.Location.Coordinate
                })
            {
                SRID = GeoConst.SRID
            };

            var storedSegment = await _context.TripSegments
                .SingleAsync(segment => segment.Id == segmentId);

            storedSegment.Geometry = savedRoute;
            storedSegment.DistanceKm = 987.65m;
            storedSegment.IsFallbackRoute = false;

            await _context.SaveChangesAsync();

            var updateCommand = CreateUpsertTripCommand(
                "Zmieniona nazwa",
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
            CreateTripSegment(
                CreateTripPoint("Kraków", 50.0647, 19.945),
                CreateTripPoint("Rzym", 41.9028, 12.4964),
                TransportTypeEnum.Train)
                });

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                created.Data.Id,
                updateCommand);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.Data!.Segments.Single().SegmentId)
                .IsEqualTo(segmentId);

            var updatedSegment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(segment => segment.Id == segmentId);

            await Assert.That(updatedSegment.Geometry.Coordinates.Length)
                .IsEqualTo(3);
            await Assert.That(updatedSegment.DistanceKm).IsEqualTo(987.65m);
            await Assert.That(updatedSegment.IsFallbackRoute).IsFalse();
        }

        [Test]
        public async Task CreateTripAsync_WhenSegmentIsCar_ShouldSaveRoadRouteThroughWaypointsInOrder()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            _roadRouting.Route = _ => RoadRoute(
                312.45m,
                (19.94, 50.06),
                (20.63, 50.87),
                (21.15, 51.40),
                (21.01, 52.23));

            var command = CreateCarTripCommand(
                "Przez Kielce i Radom",
                [Waypoint(50.87, 20.63), Waypoint(51.40, 21.15)]);

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(1);

            var routeCommand = _roadRouting.Commands[0];

            await Assert.That(routeCommand.Origin.Latitude).IsEqualTo(_krakow.Location.Y);
            await Assert.That(routeCommand.Origin.Longitude).IsEqualTo(_krakow.Location.X);
            await Assert.That(routeCommand.Destination.Latitude).IsEqualTo(_warsaw.Location.Y);
            await Assert.That(routeCommand.Destination.Longitude).IsEqualTo(_warsaw.Location.X);
            await Assert.That(routeCommand.Waypoints.Count).IsEqualTo(2);
            await Assert.That(routeCommand.Waypoints[0].Latitude).IsEqualTo(50.87);
            await Assert.That(routeCommand.Waypoints[1].Latitude).IsEqualTo(51.40);

            var segment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(item => item.TripId == result.Data!.Id);

            await Assert.That(segment.Geometry.Coordinates.Length).IsEqualTo(4);
            await Assert.That(segment.Geometry.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(segment.DistanceKm).IsEqualTo(312.45m);
            await Assert.That(segment.IsFallbackRoute).IsFalse();
            await Assert.That(segment.Waypoints!.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(segment.Waypoints.Coordinates.Length).IsEqualTo(2);
            await Assert.That(segment.Waypoints.Coordinates[0].Y).IsEqualTo(50.87);
            await Assert.That(segment.Waypoints.Coordinates[0].X).IsEqualTo(20.63);
            await Assert.That(segment.Waypoints.Coordinates[1].Y).IsEqualTo(51.40);
            await Assert.That(segment.Waypoints.Coordinates[1].X).IsEqualTo(21.15);

            var responseSegment = result.Data!.Segments.Single();

            await Assert.That(responseSegment.DistanceKm).IsEqualTo(312.45m);
            await Assert.That(responseSegment.IsFallbackRoute).IsFalse();
            await Assert.That(responseSegment.Waypoints.Count).IsEqualTo(2);
            await Assert.That(responseSegment.Waypoints[0].Latitude).IsEqualTo(50.87);
            await Assert.That(responseSegment.Waypoints[1].Longitude).IsEqualTo(21.15);
        }

        [Test]
        [Arguments(TransportTypeEnum.Plane)]
        [Arguments(TransportTypeEnum.Train)]
        [Arguments(TransportTypeEnum.Other)]
        public async Task CreateTripAsync_WhenSegmentIsNotCar_ShouldSaveStraightLineWithoutRoadRouting(TransportTypeEnum transportType)
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var command = CreateUpsertTripCommand(
                "Bez drogi",
                null,
                Utc(2025, 6, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        CreateTripPoint("Kraków", 50.0647, 19.945),
                        CreateTripPoint("Rzym", 41.9028, 12.4964),
                        transportType)
                });

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(_roadRouting.Commands).IsEmpty();

            var segment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(item => item.TripId == result.Data!.Id);

            await Assert.That(segment.Geometry.Coordinates.Length).IsEqualTo(2);
            await Assert.That(segment.IsFallbackRoute).IsTrue();
            await Assert.That(segment.Waypoints).IsNull();
            await Assert.That(result.Data!.Segments.Single().Waypoints).IsEmpty();
        }

        [Test]
        public async Task CreateTripAsync_WhenRoadRouteIsFallback_ShouldSaveItAsFallbackRoute()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            // Act
            var result = await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Bez połączenia", [Waypoint(50.87, 20.63)]));

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(1);

            var segment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(item => item.TripId == result.Data!.Id);

            await Assert.That(segment.IsFallbackRoute).IsTrue();
            await Assert.That(segment.Geometry.Coordinates.Length).IsEqualTo(3);
            await Assert.That(segment.Waypoints!.Coordinates.Length).IsEqualTo(1);
        }

        [Test]
        public async Task CreateTripAsync_WhenRoadRoutingIsUnavailable_ShouldNotCallItForRemainingCarSegments()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            _roadRouting.Route = _ => RoadRoute(
                293.41m,
                (19.945, 50.0647),
                (21.0122, 52.2297)) with
            {
                IsFallbackRoute = true,
                IsProviderUnavailable = true
            };

            // Act
            var result = await service.CreateTripAsync(user.Id, CreateThreeCarSegmentsCommand());

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(1);
            await Assert.That(_roadRouting.FallbackCommands.Count).IsEqualTo(2);

            var segments = await _context.TripSegments
                .AsNoTracking()
                .Where(item => item.TripId == result.Data!.Id)
                .ToListAsync();

            await Assert.That(segments.Count).IsEqualTo(3);
            await Assert.That(segments.All(segment => segment.IsFallbackRoute)).IsTrue();
        }

        [Test]
        public async Task CreateTripAsync_WhenOneCarSegmentHasNoRoadRoute_ShouldKeepRoutingTheOtherSegments()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();
            var calls = 0;

            _roadRouting.Route = _ => calls++ == 0
                ? RoadRoute(293.41m, (19.945, 50.0647), (21.0122, 52.2297)) with { IsFallbackRoute = true }
                : RoadRoute(1000m, (21.0122, 52.2297), (12.4964, 41.9028));

            // Act
            var result = await service.CreateTripAsync(user.Id, CreateThreeCarSegmentsCommand());

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(3);
            await Assert.That(_roadRouting.FallbackCommands).IsEmpty();
        }

        [Test]
        public async Task UpdateTripAsync_WhenCarSegmentIsUnchanged_ShouldKeepRoadRouteWithoutRoutingAgain()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            _roadRouting.Route = _ => RoadRoute(
                295.49m,
                (19.94, 50.06),
                (20.63, 50.87),
                (21.01, 52.23));

            var created = await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Pierwotna nazwa", [Waypoint(50.87, 20.63)]));

            var segmentId = created.Data!.Segments.Single().SegmentId;
            _roadRouting.Commands.Clear();

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                created.Data.Id,
                CreateCarTripCommand("Zmieniona nazwa", [Waypoint(50.87, 20.63)]));

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(_roadRouting.Commands).IsEmpty();
            await Assert.That(result.Data!.Segments.Single().SegmentId).IsEqualTo(segmentId);

            var segment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(item => item.Id == segmentId);

            await Assert.That(segment.Geometry.Coordinates.Length).IsEqualTo(3);
            await Assert.That(segment.DistanceKm).IsEqualTo(295.49m);
            await Assert.That(segment.IsFallbackRoute).IsFalse();
        }

        [Test]
        public async Task UpdateTripAsync_WhenWaypointsChange_ShouldRouteAgainAndReplaceSegment()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            _roadRouting.Route = _ => RoadRoute(
                295.49m,
                (19.94, 50.06),
                (20.63, 50.87),
                (21.01, 52.23));

            var created = await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Przez Kielce", [Waypoint(50.87, 20.63)]));

            var previousSegmentId = created.Data!.Segments.Single().SegmentId;
            _roadRouting.Commands.Clear();

            _roadRouting.Route = _ => RoadRoute(
                304.93m,
                (19.94, 50.06),
                (21.15, 51.40),
                (21.01, 52.23));

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                created.Data.Id,
                CreateCarTripCommand("Przez Radom", [Waypoint(51.40, 21.15)]));

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(_roadRouting.Commands.Count).IsEqualTo(1);
            await Assert.That(_roadRouting.Commands[0].Waypoints.Single().Latitude).IsEqualTo(51.40);

            var responseSegment = result.Data!.Segments.Single();

            await Assert.That(responseSegment.SegmentId).IsNotEqualTo(previousSegmentId);
            await Assert.That(responseSegment.DistanceKm).IsEqualTo(304.93m);
            await Assert.That(responseSegment.Waypoints.Single().Latitude).IsEqualTo(51.40);

            var previousSegment = await _context.TripSegments
                .IgnoreQueryFilters()
                .AsNoTracking()
                .SingleAsync(item => item.Id == previousSegmentId);

            await Assert.That(previousSegment.IsDeleted).IsTrue();
        }

        [Test]
        public async Task UpdateTripAsync_WhenKeptCarSegmentHasFallbackRoute_ShouldKeepItWithoutRoutingAgain()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var created = await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Najpierw bez drogi", null));

            var segmentId = created.Data!.Segments.Single().SegmentId;
            _roadRouting.Commands.Clear();

            // Act
            var result = await service.UpdateTripAsync(
                user.Id,
                created.Data.Id,
                CreateCarTripCommand("Nowa nazwa", null));

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(_roadRouting.Commands).IsEmpty();
            await Assert.That(result.Data!.Segments.Single().SegmentId).IsEqualTo(segmentId);

            var segment = await _context.TripSegments
                .AsNoTracking()
                .SingleAsync(item => item.Id == segmentId);

            await Assert.That(segment.IsFallbackRoute).IsTrue();
            await Assert.That(segment.Geometry.Coordinates.Length).IsEqualTo(2);
        }

        [Test]
        public async Task GetTripDetailsAsync_ShouldReturnWaypointsInOrder()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            var created = await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Z punktami", [Waypoint(50.87, 20.63), Waypoint(51.40, 21.15)]));

            // Act
            var result = await service.GetTripDetailsAsync(user.Id, created.Data!.Id);

            // Assert
            var waypoints = result.Data!.Segments.Single().Waypoints;

            await Assert.That(waypoints.Count).IsEqualTo(2);
            await Assert.That(waypoints[0].Latitude).IsEqualTo(50.87);
            await Assert.That(waypoints[0].Longitude).IsEqualTo(20.63);
            await Assert.That(waypoints[1].Latitude).IsEqualTo(51.40);
            await Assert.That(waypoints[1].Longitude).IsEqualTo(21.15);
        }

        [Test]
        public async Task GetTripRoutesAsync_ShouldReturnWaypointsInOrder()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var service = CreateManagementService();

            await service.CreateTripAsync(
                user.Id,
                CreateCarTripCommand("Z punktami", [Waypoint(50.87, 20.63), Waypoint(51.40, 21.15)]));

            // Act
            var result = await service.GetTripRoutesAsync(user.Id);

            // Assert
            var waypoints = result.Data!.Single().Segments.Single().Waypoints;

            await Assert.That(waypoints.Count).IsEqualTo(2);
            await Assert.That(waypoints[0].Latitude).IsEqualTo(50.87);
            await Assert.That(waypoints[1].Longitude).IsEqualTo(21.15);
        }

        [Test]
        public async Task CreateTripAsync_WhenPlacesAreNonCatalogResolvedPlaces_ShouldPersistTripAndSegments()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var nonCatalogOrigin = new Place
            {
                Name = "Zakopane",
                CountryId = _poland.Id,
                IsCatalogPlace = false,
                OsmId = "N:240109189",
                Location = new Point(19.9496, 49.2992) { SRID = GeoConst.SRID }
            };

            _context.Places.Add(nonCatalogOrigin);
            await _context.SaveChangesAsync();

            var service = CreateManagementService();
            var command = CreateUpsertTripCommand(
                "Wyjazd w Tatry",
                null,
                Utc(2025, 7, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        new TripPointCommand { PlaceId = nonCatalogOrigin.Id },
                        new TripPointCommand { PlaceId = _krakow.Id },
                        TransportTypeEnum.Train)
                });

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(result.Data!.Segments.Single().Origin.PlaceId).IsEqualTo(nonCatalogOrigin.Id);
            await Assert.That(result.Data.Segments.Single().Origin.Name).IsEqualTo("Zakopane");
        }

        [Test]
        public async Task CreateTripAsync_WhenPlacesAreNonCatalogResolvedPlaces_ShouldPersistTripAndCountVisitedCountries()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var nonCatalogOrigin = new Place
            {
                Name = "Zakopane",
                CountryId = _poland.Id,
                IsCatalogPlace = false,
                OsmId = "N:240109189",
                Location = new Point(19.9496, 49.2992) { SRID = GeoConst.SRID }
            };

            _context.Places.Add(nonCatalogOrigin);
            await _context.SaveChangesAsync();

            var service = CreateManagementService();
            var command = CreateUpsertTripCommand(
                "Wyjazd z nie-katalogowego miejsca",
                null,
                Utc(2025, 7, 1),
                null,
                new[]
                {
                    CreateTripSegment(
                        new TripPointCommand { PlaceId = nonCatalogOrigin.Id },
                        new TripPointCommand { PlaceId = _rome.Id },
                        TransportTypeEnum.Plane)
                });

            // Act
            var result = await service.CreateTripAsync(user.Id, command);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);

            var segment = result.Data!.Segments.Single();
            await Assert.That(segment.Origin.PlaceId).IsEqualTo(nonCatalogOrigin.Id);
            await Assert.That(segment.Origin.Name).IsEqualTo("Zakopane");

            var visitedCountries = await service.GetVisitedCountriesAsync(user.Id);
            await Assert.That(visitedCountries.Data!.Select(c => c.CountryCode).SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }
        #endregion

        #region Travel map
        [Test]
        public async Task GetTravelMapAsync_ShouldAggregateCountriesTripsPlacesAndBounds()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var trip = await AddTripAsync(
                user,
                Utc(2025, 5, 1),
                title: "Eurotrip",
                endDate: Utc(2025, 5, 10));

            await AddSegmentAsync(
                trip,
                orderIndex: 0,
                transportType: TransportTypeEnum.Train,
                distanceKm: 100.25m,
                origin: _krakow,
                destination: _warsaw,
                route: new[]
                {
                    _krakow.Location.Coordinate,
                    _warsaw.Location.Coordinate
                });

            await AddSegmentAsync(
                trip,
                orderIndex: 1,
                transportType: TransportTypeEnum.Plane,
                distanceKm: 1300.75m,
                origin: _warsaw,
                destination: _rome,
                route: new[]
                {
                    _warsaw.Location.Coordinate,
                    _rome.Location.Coordinate
                });

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            var map = result.Data!;

            await Assert.That(map.VisitedCountries.Count).IsEqualTo(2);
            await Assert.That(map.VisitedCountries.Select(c => c.IsoCode).SequenceEqual(new[] { "IT", "PL" })).IsTrue();

            var poland = map.VisitedCountries.Single(c => c.IsoCode == "PL");
            await Assert.That(poland.TripCount).IsEqualTo(1);
            await Assert.That(poland.FirstVisitedAt).IsEqualTo(Utc(2025, 5, 1));
            await Assert.That(poland.LastVisitedAt).IsEqualTo(Utc(2025, 5, 10));

            var returnedTrip = map.Trips.Single();
            await Assert.That(returnedTrip.TripId).IsEqualTo(trip.Id);
            await Assert.That(returnedTrip.Title).IsEqualTo("Eurotrip");
            await Assert.That(returnedTrip.StartDate).IsEqualTo(Utc(2025, 5, 1));
            await Assert.That(returnedTrip.EndDate).IsEqualTo(Utc(2025, 5, 10));
            await Assert.That(returnedTrip.TotalDistanceKm).IsEqualTo(1401.00m);
            await Assert.That(returnedTrip.Segments.Select(s => s.OrderIndex).SequenceEqual(new[] { 0, 1 })).IsTrue();
            await Assert.That(returnedTrip.Segments[0].TransportType).IsEqualTo(TransportTypeEnum.Train);
            await Assert.That(returnedTrip.Segments[0].EncodedPolyline).IsNotEmpty();

            await Assert.That(map.Places.Count).IsEqualTo(3);
            await Assert.That(map.Places.Select(p => p.PlaceId).Distinct().Count()).IsEqualTo(3);

            await Assert.That(map.Bounds).IsNotNull();
            await Assert.That(map.Bounds!.MinLatitude).IsEqualTo(41.90);
            await Assert.That(map.Bounds.MaxLatitude).IsEqualTo(52.23);
            await Assert.That(map.Bounds.MinLongitude).IsEqualTo(12.49);
            await Assert.That(map.Bounds.MaxLongitude).IsEqualTo(21.01);
        }

        [Test]
        public async Task GetTravelMapAsync_WhenLandRouteCrossesTransitCountry_ShouldIncludeTransitCountry()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var austria = CreateCountry("Austria", "AT");
            austria.Boundary = CreateCountryBoundary(15.0, 47.0, 17.0, 48.0);
            _context.Countries.Add(austria);
            await _context.SaveChangesAsync();

            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 6, 1), "Do Włoch autem");

            await AddSegmentAsync(
                trip,
                orderIndex: 0,
                transportType: TransportTypeEnum.Car,
                origin: _krakow,
                destination: _rome,
                route: new[]
                {
                    _krakow.Location.Coordinate,
                    new Coordinate(16.00, 47.50),
                    _rome.Location.Coordinate
                });

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            var codes = result.Data!.VisitedCountries.Select(c => c.IsoCode).ToList();
            await Assert.That(codes).Contains("PL");
            await Assert.That(codes).Contains("AT");
            await Assert.That(codes).Contains("IT");
        }

        [Test]
        public async Task GetTravelMapAsync_WhenFlightCrossesThirdCountry_ShouldOnlyIncludeOriginAndDestinationCountries()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var austria = CreateCountry("Austria", "AT");
            austria.Boundary = CreateCountryBoundary(15.0, 47.0, 17.0, 48.0);
            _context.Countries.Add(austria);
            await _context.SaveChangesAsync();

            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 6, 1), "Lot do Rzymu");

            await AddSegmentAsync(
                trip,
                orderIndex: 0,
                transportType: TransportTypeEnum.Plane,
                origin: _krakow,
                destination: _rome,
                route: new[]
                {
                    _krakow.Location.Coordinate,
                    new Coordinate(16.00, 47.50),
                    _rome.Location.Coordinate
                });

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            var codes = result.Data!.VisitedCountries.Select(c => c.IsoCode).ToList();
            await Assert.That(codes).Contains("PL");
            await Assert.That(codes).Contains("IT");
            await Assert.That(codes).DoesNotContain("AT");
        }

        [Test]
        public async Task GetTravelMapAsync_ShouldSimplifyRouteAndEncodeValidPolyline()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));

            await AddSegmentAsync(
                trip,
                orderIndex: 0,
                origin: _krakow,
                destination: _warsaw,
                route: new[]
                {
                    new Coordinate(10.0000, 50.0000),
                    new Coordinate(10.1000, 50.0001),
                    new Coordinate(10.2000, 50.0000)
                });

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            var encoded = result.Data!.Trips.Single().Segments.Single().EncodedPolyline;
            var decoded = DecodePolyline(encoded);

            await Assert.That(decoded.Count).IsEqualTo(2);
            await Assert.That(decoded[0]).IsEqualTo(Point(50.0000, 10.0000));
            await Assert.That(decoded[1]).IsEqualTo(Point(50.0000, 10.2000));
        }

        [Test]
        public async Task GetTravelMapAsync_WhenCountryVisitedAcrossMultipleTrips_ShouldCalculateStatsAndDatesProperly()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var firstTrip = await AddTripAsync(user, Utc(2023, 4, 10), "Wiosna 2023", endDate: null);
            var secondTrip = await AddTripAsync(user, Utc(2025, 8, 1), "Lato 2025", endDate: Utc(2025, 8, 15));

            var plRoute1 = new[] { _krakow.Location.Coordinate, _warsaw.Location.Coordinate };
            var plRoute2 = new[] { _warsaw.Location.Coordinate, _krakow.Location.Coordinate };

            await AddSegmentAsync(firstTrip, 0, origin: _krakow, destination: _warsaw, route: plRoute1);
            await AddSegmentAsync(firstTrip, 1, origin: _warsaw, destination: _krakow, route: plRoute2);
            await AddSegmentAsync(secondTrip, 0, origin: _krakow, destination: _warsaw, route: plRoute1);

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            var poland = result.Data!.VisitedCountries.Single();
            await Assert.That(poland.IsoCode).IsEqualTo("PL");
            await Assert.That(poland.TripCount).IsEqualTo(2);
            await Assert.That(poland.FirstVisitedAt).IsEqualTo(Utc(2023, 4, 10));
            await Assert.That(poland.LastVisitedAt).IsEqualTo(Utc(2025, 8, 15));
        }

        [Test]
        public async Task GetTravelMapAsync_WhenUserHasNoTrips_ShouldReturnEmptyCollectionsAndNullBounds()
        {
            // Arrange
            var user = await AddUserAsync();

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.VisitedCountries).IsEmpty();
            await Assert.That(result.Data.Trips).IsEmpty();
            await Assert.That(result.Data.Places).IsEmpty();
            await Assert.That(result.Data.Bounds).IsNull();
        }

        [Test]
        public async Task GetTravelMapAsync_ShouldFilterByYearAndExcludeSoftDeletedEntities()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var user = await AddUserAsync();
            var trip2024 = await AddTripAsync(user, Utc(2024, 5, 1), "2024");
            var active2025 = await AddTripAsync(user, Utc(2025, 5, 1), "Active 2025");
            var deleted2025 = await AddTripAsync(user, Utc(2025, 6, 1), "Deleted 2025");

            await AddSegmentAsync(trip2024, 0, origin: _rome, destination: _rome, route: new[] { _rome.Location.Coordinate, _rome.Location.Coordinate });
            await AddSegmentAsync(active2025, 0, origin: _krakow, destination: _warsaw, route: new[] { _krakow.Location.Coordinate, _warsaw.Location.Coordinate });
            await AddSegmentAsync(deleted2025, 0, origin: _rome, destination: _rome, route: new[] { _rome.Location.Coordinate, _rome.Location.Coordinate });

            _context.Remove(deleted2025);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id, year: 2025);

            // Assert
            await Assert.That(result.Data!.Trips.Single().TripId).IsEqualTo(active2025.Id);
            await Assert.That(result.Data.VisitedCountries.Single().IsoCode).IsEqualTo("PL");
        }

        [Test]
        public async Task GetTravelMapAsync_ShouldEnforceProfilePrivacy()
        {
            // Arrange
            var requester = await AddUserAsync(isPublic: false);
            var privateTarget = await AddUserAsync(isPublic: false);
            var publicTarget = await AddUserAsync(isPublic: true);

            var privateTrip = await AddTripAsync(privateTarget, Utc(2025, 1, 1));
            var publicTrip = await AddTripAsync(publicTarget, Utc(2025, 2, 1));
            await AddSegmentAsync(privateTrip, 0);
            await AddSegmentAsync(publicTrip, 0);

            // Act
            var ownerResult = await _sut.GetTravelMapAsync(privateTarget.Id, privateTarget.Id);
            var publicResult = await _sut.GetTravelMapAsync(requester.Id, publicTarget.Id);
            var forbiddenResult = await _sut.GetTravelMapAsync(requester.Id, privateTarget.Id);

            // Assert
            await Assert.That(ownerResult.IsSuccess).IsTrue();
            await Assert.That(ownerResult.Data!.Trips.Single().TripId).IsEqualTo(privateTrip.Id);

            await Assert.That(publicResult.IsSuccess).IsTrue();
            await Assert.That(publicResult.Data!.Trips.Single().TripId).IsEqualTo(publicTrip.Id);

            await Assert.That(forbiddenResult.IsSuccess).IsFalse();
            await Assert.That(forbiddenResult.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(forbiddenResult.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
        }

        private static List<GeoCoordinate> DecodePolyline(string encoded)
        {
            var points = new List<GeoCoordinate>();
            int index = 0, lat = 0, lng = 0;

            while (index < encoded.Length)
            {
                lat += DecodeNextValue(encoded, ref index);
                lng += DecodeNextValue(encoded, ref index);
                points.Add(new GeoCoordinate
                {
                    Latitude = Math.Round(lat / 1e5, 5),
                    Longitude = Math.Round(lng / 1e5, 5)
                });
            }

            return points;
        }

        private static int DecodeNextValue(string encoded, ref int index)
        {
            int result = 0, shift = 0, b;
            do
            {
                b = encoded[index++] - 63;
                result |= (b & 0x1f) << shift;
                shift += 5;
            } while (b >= 0x20);

            return (result & 1) != 0 ? ~(result >> 1) : (result >> 1);
        }

        [Test]
        public async Task GetTravelMapAsync_WhenRouteIsFallbackStraightLine_ShouldNotIncludeTransitCountries()
        {
            // Arrange
            await SetDistinctCountryBoundariesAsync();

            var austria = CreateCountry("Austria", "AT");
            austria.Boundary = CreateCountryBoundary(15.0, 47.0, 17.0, 48.0);
            _context.Countries.Add(austria);
            await _context.SaveChangesAsync();

            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 6, 1), "Pociąg / fallback do Rzymu");

            await AddSegmentAsync(
                trip,
                orderIndex: 0,
                transportType: TransportTypeEnum.Train,
                isFallbackRoute: true,
                origin: _krakow,
                destination: _rome,
                route: new[]
                {
                    _krakow.Location.Coordinate,
                    new Coordinate(16.00, 47.50),
                    _rome.Location.Coordinate
                });

            // Act
            var result = await _sut.GetTravelMapAsync(user.Id);

            // Assert
            var codes = result.Data!.VisitedCountries.Select(c => c.IsoCode).ToList();
            await Assert.That(codes).Contains("PL");
            await Assert.That(codes).Contains("IT");
            await Assert.That(codes).DoesNotContain("AT");
        }
        #endregion
    }
}