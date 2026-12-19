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
using Services.Interfaces;
using Services.Response.Analytics;
using Services.Services;
using System.Text.Json;
using Testcontainers.PostgreSql;
using Tests.Fakes;

namespace Tests.Services
{
    public class AnalyticsServicesTest
    {
        #region Configuration and Setup
        private AppDbContext _context = null!;
        private static PostgreSqlContainer _dbContainer = null!;
        private static string _connectionString = null!;

        private IAnalyticsServices _sut = null!;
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

            _sut = new AnalyticsServices(
                _context,
                new LoggerFactory().CreateLogger<AnalyticsServices>(),
                new FakeCancellationTokenAccessor(),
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
            DateTime? endDate = null)
        {
            var trip = new Trip
            {
                UserId = user.Id,
                Title = title,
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
            decimal distanceKm = 100m,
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
                IsFallbackRoute = true,
                Geometry = new LineString(new[]
                {
                    originPlace.Location.Coordinate,
                    destinationPlace.Location.Coordinate
                })
                { SRID = GeoConst.SRID }
            };

            _context.TripSegments.Add(segment);
            await _context.SaveChangesAsync();

            return segment;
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
        #endregion

        #region Aggregation
        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldAggregateAllMetrics()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1), endDate: Utc(2025, 5, 10));

            await AddSegmentAsync(trip, 0, TransportTypeEnum.Car, 100.25m, _krakow, _warsaw);
            await AddSegmentAsync(trip, 1, TransportTypeEnum.Plane, 900.50m, _warsaw, _rome);
            await AddSegmentAsync(trip, 2, TransportTypeEnum.Train, 50m, _rome, _rome);
            await AddSegmentAsync(trip, 3, TransportTypeEnum.Other, 9.25m, _krakow, _rome);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.IsSuccess).IsTrue();

            var analytics = result.Data!;
            await Assert.That(analytics.CompletedTrips).IsEqualTo(1);
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(1060m);
            await Assert.That(analytics.DistanceByTransport.CarKm).IsEqualTo(100.25m);
            await Assert.That(analytics.DistanceByTransport.PlaneKm).IsEqualTo(900.50m);
            await Assert.That(analytics.DistanceByTransport.TrainKm).IsEqualTo(50m);
            await Assert.That(analytics.DistanceByTransport.OtherKm).IsEqualTo(9.25m);

            await Assert.That(analytics.UniquePlacesCount).IsEqualTo(3);
            await Assert.That(analytics.UniquePlaces.Select(p => p.Name).SequenceEqual(new[] { "Kraków", "Rzym", "Warszawa" })).IsTrue();

            var krakow = analytics.UniquePlaces.Single(p => p.Name == "Kraków");
            await Assert.That(krakow.PlaceId).IsEqualTo(_krakow.Id);
            await Assert.That(krakow.CountryCode).IsEqualTo("PL");
            await Assert.That(krakow.Latitude).IsEqualTo(50.06);
            await Assert.That(krakow.Longitude).IsEqualTo(19.94);

            await Assert.That(analytics.VisitedCountriesCount).IsEqualTo(2);
            await Assert.That(analytics.VisitedCountryCodes.SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenUserHasNoTrips_ShouldReturnZeroMetrics()
        {
            // Arrange
            var user = await AddUserAsync();

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);

            var analytics = result.Data!;
            await Assert.That(analytics.CompletedTrips).IsEqualTo(0);
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(0m);
            await Assert.That(analytics.DistanceByTransport.CarKm).IsEqualTo(0m);
            await Assert.That(analytics.DistanceByTransport.PlaneKm).IsEqualTo(0m);
            await Assert.That(analytics.DistanceByTransport.TrainKm).IsEqualTo(0m);
            await Assert.That(analytics.DistanceByTransport.OtherKm).IsEqualTo(0m);
            await Assert.That(analytics.UniquePlacesCount).IsEqualTo(0);
            await Assert.That(analytics.UniquePlaces).IsEmpty();
            await Assert.That(analytics.VisitedCountriesCount).IsEqualTo(0);
            await Assert.That(analytics.VisitedCountryCodes).IsEmpty();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTripHasNoSegments_ShouldReturnEmptyListsAndZeroDistance()
        {
            // Arrange
            var user = await AddUserAsync();
            await AddTripAsync(user, Utc(2025, 5, 1), endDate: Utc(2025, 5, 10));

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            var analytics = result.Data!;
            await Assert.That(analytics.CompletedTrips).IsEqualTo(1);
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(0m);
            await Assert.That(analytics.UniquePlaces).IsEmpty();
            await Assert.That(analytics.VisitedCountryCodes).IsEmpty();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldOnlyCountTripsEndedInThePastAsCompleted()
        {
            // Arrange
            var user = await AddUserAsync();
            var now = DateTime.UtcNow;

            await AddTripAsync(user, Utc(2025, 1, 1), "Completed", now.AddDays(-1));
            await AddTripAsync(user, Utc(2025, 2, 1), "Ongoing", null);
            await AddTripAsync(user, Utc(2025, 3, 1), "Planned", now.AddDays(1));

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.CompletedTrips).IsEqualTo(1);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldIncludeDistanceOfTripsWithoutEndDate()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 5, 1));
            await AddSegmentAsync(trip, 0, TransportTypeEnum.Car, 123.45m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.CompletedTrips).IsEqualTo(0);
            await Assert.That(result.Data.TotalDistanceKm).IsEqualTo(123.45m);
            await Assert.That(result.Data.DistanceByTransport.CarKm).IsEqualTo(123.45m);
        }
        #endregion

        #region Year filter
        [Test]
        public async Task GetTravelAnalyticsAsync_WhenYearIsNull_ShouldIncludeAllYears()
        {
            // Arrange
            var user = await AddUserAsync();
            var older = await AddTripAsync(user, Utc(2023, 1, 1));
            var newer = await AddTripAsync(user, Utc(2025, 1, 1));
            await AddSegmentAsync(older, 0, distanceKm: 10m);
            await AddSegmentAsync(newer, 0, distanceKm: 20m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.TotalDistanceKm).IsEqualTo(30m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenYearIsSet_ShouldFilterByTripStartYear()
        {
            // Arrange
            var user = await AddUserAsync();
            var lastOf2024 = await AddTripAsync(user, Utc(2024, 12, 31, 23, 59));
            var firstOf2025 = await AddTripAsync(user, Utc(2025, 1, 1));
            var lastOf2025 = await AddTripAsync(user, Utc(2025, 12, 31, 23, 59));
            var firstOf2026 = await AddTripAsync(user, Utc(2026, 1, 1));

            await AddSegmentAsync(lastOf2024, 0, distanceKm: 10m);
            await AddSegmentAsync(firstOf2025, 0, TransportTypeEnum.Car, 20m);
            await AddSegmentAsync(lastOf2025, 0, TransportTypeEnum.Plane, 30m);
            await AddSegmentAsync(firstOf2026, 0, distanceKm: 40m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id, year: 2025);

            // Assert
            var analytics = result.Data!;
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(50m);
            await Assert.That(analytics.DistanceByTransport.CarKm).IsEqualTo(20m);
            await Assert.That(analytics.DistanceByTransport.PlaneKm).IsEqualTo(30m);
            await Assert.That(analytics.DistanceByTransport.TrainKm).IsEqualTo(0m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTripStartsInYearButEndsNextYear_ShouldMatchOnlyStartYear()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2024, 12, 20), endDate: Utc(2025, 1, 5));
            await AddSegmentAsync(trip, 0, distanceKm: 15m);

            // Act
            var startYear = await _sut.GetTravelAnalyticsAsync(user.Id, year: 2024);
            var endYear = await _sut.GetTravelAnalyticsAsync(user.Id, year: 2025);

            // Assert
            await Assert.That(startYear.Data!.CompletedTrips).IsEqualTo(1);
            await Assert.That(startYear.Data.TotalDistanceKm).IsEqualTo(15m);
            await Assert.That(endYear.Data!.CompletedTrips).IsEqualTo(0);
            await Assert.That(endYear.Data.TotalDistanceKm).IsEqualTo(0m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenNoTripsInYear_ShouldReturnZeroMetrics()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(trip, 0);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id, year: 2020);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.CompletedTrips).IsEqualTo(0);
            await Assert.That(result.Data.TotalDistanceKm).IsEqualTo(0m);
            await Assert.That(result.Data.UniquePlaces).IsEmpty();
            await Assert.That(result.Data.VisitedCountryCodes).IsEmpty();
        }
        #endregion

        #region Deduplication
        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldDeduplicatePlacesAndCountriesAcrossTrips()
        {
            // Arrange
            var user = await AddUserAsync();
            var first = await AddTripAsync(user, Utc(2024, 1, 1));
            var second = await AddTripAsync(user, Utc(2025, 1, 1));

            await AddSegmentAsync(first, 0, origin: _krakow, destination: _rome);
            await AddSegmentAsync(first, 1, origin: _rome, destination: _warsaw);
            await AddSegmentAsync(second, 0, origin: _warsaw, destination: _krakow);
            await AddSegmentAsync(second, 1, origin: _krakow, destination: _krakow);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            var analytics = result.Data!;
            await Assert.That(analytics.UniquePlacesCount).IsEqualTo(3);
            await Assert.That(analytics.UniquePlaces.Select(p => p.PlaceId).Distinct().Count()).IsEqualTo(3);
            await Assert.That(analytics.UniquePlaces.Select(p => p.PlaceId).SequenceEqual(new[] { _krakow.Id, _rome.Id, _warsaw.Id })).IsTrue();
            await Assert.That(analytics.VisitedCountriesCount).IsEqualTo(2);
            await Assert.That(analytics.VisitedCountryCodes.SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenOnlyOnePlaceIsVisited_ShouldReturnSinglePlaceAndCountry()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0, origin: _krakow, destination: _krakow);
            await AddSegmentAsync(trip, 1, origin: _krakow, destination: _krakow);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.UniquePlacesCount).IsEqualTo(1);
            await Assert.That(result.Data.UniquePlaces.Single().PlaceId).IsEqualTo(_krakow.Id);
            await Assert.That(result.Data.VisitedCountryCodes.Single()).IsEqualTo("PL");
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenPlacesShareName_ShouldKeepBothAndOrderDeterministically()
        {
            // Arrange
            var user = await AddUserAsync();
            var duplicate = CreatePlace("Kraków", _poland, 20.00, 51.00);

            _context.Places.Add(duplicate);
            await _context.SaveChangesAsync();

            var trip = await AddTripAsync(user, Utc(2025, 1, 1));
            await AddSegmentAsync(trip, 0, origin: _krakow, destination: duplicate);

            // Act
            var first = await _sut.GetTravelAnalyticsAsync(user.Id);
            var second = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            var places = first.Data!.UniquePlaces;
            await Assert.That(first.Data.UniquePlacesCount).IsEqualTo(2);
            await Assert.That(places.Select(place => place.PlaceId).Distinct().Count()).IsEqualTo(2);
            await Assert.That(places.All(place => place.Name == "Kraków")).IsTrue();
            await Assert.That(places.Any(place => place.PlaceId == _krakow.Id)).IsTrue();
            await Assert.That(places.Any(place => place.PlaceId == duplicate.Id)).IsTrue();

            var expectedOrder = await _context.Places
                .Where(place => place.Id == _krakow.Id || place.Id == duplicate.Id)
                .OrderBy(place => place.Name)
                .ThenBy(place => place.Id)
                .Select(place => place.Id)
                .ToListAsync();

            await Assert.That(places.Select(place => place.PlaceId).SequenceEqual(expectedOrder)).IsTrue();
            await Assert.That(places.Select(place => place.PlaceId)
                .SequenceEqual(second.Data!.UniquePlaces.Select(place => place.PlaceId))).IsTrue();
        }
        #endregion

        #region Filtering
        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldNotIncludeOtherUsers()
        {
            // Arrange
            var user = await AddUserAsync();
            var otherUser = await AddUserAsync(isPublic: true);
            var otherTrip = await AddTripAsync(otherUser, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(otherTrip, 0, distanceKm: 999m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            await Assert.That(result.Data!.CompletedTrips).IsEqualTo(0);
            await Assert.That(result.Data.TotalDistanceKm).IsEqualTo(0m);
            await Assert.That(result.Data.UniquePlaces).IsEmpty();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_ShouldExcludeSoftDeletedTripsAndSegments()
        {
            // Arrange
            var user = await AddUserAsync();
            var deletedTrip = await AddTripAsync(user, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            var activeTrip = await AddTripAsync(user, Utc(2024, 1, 1), endDate: Utc(2024, 1, 2));

            await AddSegmentAsync(deletedTrip, 0, distanceKm: 500m, origin: _krakow, destination: _warsaw);
            await AddSegmentAsync(activeTrip, 0, distanceKm: 25m, origin: _krakow, destination: _rome);
            var deletedSegment = await AddSegmentAsync(activeTrip, 1, distanceKm: 300m, origin: _rome, destination: _warsaw);

            _context.Remove(deletedTrip);
            _context.Remove(deletedSegment);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);

            // Assert
            var analytics = result.Data!;
            await Assert.That(analytics.CompletedTrips).IsEqualTo(1);
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(25m);
            await Assert.That(analytics.UniquePlacesCount).IsEqualTo(2);
            await Assert.That(analytics.UniquePlaces.Select(p => p.Name).SequenceEqual(new[] { "Kraków", "Rzym" })).IsTrue();
            await Assert.That(analytics.VisitedCountryCodes.SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }
        #endregion

        #region Privacy
        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetIsNull_ShouldReturnOwnAnalytics()
        {
            // Arrange
            var user = await AddUserAsync(isPublic: false);
            var trip = await AddTripAsync(user, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(trip, 0, distanceKm: 42m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id, targetUserId: null);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.TotalDistanceKm).IsEqualTo(42m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenOwnerHasPrivateProfile_ShouldReturnAnalytics()
        {
            // Arrange
            var owner = await AddUserAsync(isPublic: false);
            var trip = await AddTripAsync(owner, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(trip, 0, distanceKm: 42m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(owner.Id, owner.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.TotalDistanceKm).IsEqualTo(42m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetProfileIsPublic_ShouldReturnAnalytics()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            var trip = await AddTripAsync(target, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(trip, 0, distanceKm: 42m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.TotalDistanceKm).IsEqualTo(42m);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetAndYearAreSet_ShouldCombinePrivacyAndYearFilter()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);

            var target2024 = await AddTripAsync(target, Utc(2024, 5, 1), endDate: Utc(2024, 5, 2));
            var target2025 = await AddTripAsync(target, Utc(2025, 5, 1), endDate: Utc(2025, 5, 2));
            var requester2025 = await AddTripAsync(requester, Utc(2025, 6, 1), endDate: Utc(2025, 6, 2));

            await AddSegmentAsync(target2024, 0, distanceKm: 10m);
            await AddSegmentAsync(target2025, 0, TransportTypeEnum.Plane, 20m, _krakow, _rome);
            await AddSegmentAsync(requester2025, 0, distanceKm: 30m, origin: _warsaw, destination: _warsaw);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(requester.Id, target.Id, year: 2025);

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);

            var analytics = result.Data!;
            await Assert.That(analytics.CompletedTrips).IsEqualTo(1);
            await Assert.That(analytics.TotalDistanceKm).IsEqualTo(20m);
            await Assert.That(analytics.DistanceByTransport.PlaneKm).IsEqualTo(20m);
            await Assert.That(analytics.UniquePlacesCount).IsEqualTo(2);
            await Assert.That(analytics.VisitedCountryCodes.SequenceEqual(new[] { "IT", "PL" })).IsTrue();
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetProfileIsPrivate_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: false);
            await AddTripAsync(target, Utc(2025, 1, 1));

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
            await Assert.That(result.Message).IsEqualTo("User was not found.");
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetDoesNotExist_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync();

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(requester.Id, Guid.NewGuid());

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
        }

        [Test]
        public async Task GetTravelAnalyticsAsync_WhenTargetAccountIsDeleted_ShouldReturnNotFound()
        {
            // Arrange
            var requester = await AddUserAsync();
            var target = await AddUserAsync(isPublic: true);
            await AddTripAsync(target, Utc(2025, 1, 1));

            _context.Remove(target);
            await _context.SaveChangesAsync();

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(requester.Id, target.Id);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.NotFound);
        }
        #endregion

        #region Serialization
        [Test]
        public async Task TravelAnalyticsResponse_ShouldSerializeTransportBreakdownWithAllModes()
        {
            // Arrange
            var user = await AddUserAsync();
            var trip = await AddTripAsync(user, Utc(2025, 1, 1), endDate: Utc(2025, 1, 2));
            await AddSegmentAsync(trip, 0, TransportTypeEnum.Car, 12.5m);

            // Act
            var result = await _sut.GetTravelAnalyticsAsync(user.Id);
            var json = JsonSerializer.Serialize(result.Data, JsonSerializerOptions.Web);

            // Assert
            await Assert.That(json).Contains("\"carKm\":12.5");
            await Assert.That(json).Contains("\"planeKm\":0");
            await Assert.That(json).Contains("\"trainKm\":0");
            await Assert.That(json).Contains("\"otherKm\":0");
        }
        #endregion
    }
}
