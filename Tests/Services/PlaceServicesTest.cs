using Api.Request.Place;
using Api.Validators.Validators.Place;
using Domain.Const;
using Domain.Models;
using Infrastructure;
using Infrastructure.Interceptors;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Npgsql;
using Services.Command.Place;
using Services.Interfaces;
using Services.Services;
using Testcontainers.PostgreSql;
using Tests.Fakes;

namespace Tests.Services
{
    public class PlaceServicesTest
    {
        #region Configuration and Setup
        private AppDbContext _context = null!;
        private static PostgreSqlContainer _dbContainer = null!;
        private static string _connectionString = null!;

        private IPlaceServices _sut = null!;
        private string _currentSchema = null!;
        private Country _poland = null!;
        private Country _italy = null!;
        private Place _krakow = null!;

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
                    "-c", "shared_buffers=256MB")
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

            _poland = CreateCountry("Poland", "PL", 14.0, 49.0, 24.5, 55.0);
            _italy = CreateCountry("Italy", "IT", 6.5, 36.5, 18.6, 47.1);

            _krakow = new Place
            {
                Name = "Kraków",
                Country = _poland,
                IsCatalogPlace = true,
                Location = new Point(19.94, 50.06) { SRID = GeoConst.SRID }
            };

            _context.Places.Add(_krakow);
            _context.Countries.AddRange(_poland, _italy);
            await _context.SaveChangesAsync();

            _sut = new PlaceServices(
                _context,
                new LoggerFactory().CreateLogger<PlaceServices>(),
                new FakeCancellationTokenAccessor());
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

        private static Country CreateCountry(
            string name,
            string code,
            double minLon,
            double minLat,
            double maxLon,
            double maxLat)
        {
            var ring = GeometryFactory.CreateLinearRing(new[]
            {
                new Coordinate(minLon, minLat),
                new Coordinate(maxLon, minLat),
                new Coordinate(maxLon, maxLat),
                new Coordinate(minLon, maxLat),
                new Coordinate(minLon, minLat)
            });

            var polygon = GeometryFactory.CreatePolygon(ring);

            return new Country
            {
                Name = name,
                Code = code,
                Boundary = GeometryFactory.CreateMultiPolygon(new[] { polygon })
            };
        }

        private static ResolvePlaceCommand CreateResolveCommand(
            long osmId = 123456789L,
            string name = "Zakopane",
            string countryCode = "PL",
            double longitude = 19.9496,
            double latitude = 49.2992)
            => new()
            {
                OsmId = osmId,
                Name = name,
                CountryCode = countryCode,
                Location = GeometryFactory.CreatePoint(new Coordinate(longitude, latitude))
            };

        private static readonly GeometryFactory GeometryFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: GeoConst.SRID);

        #endregion

        #region SearchPlacesAsync
        [Test]
        public async Task SearchPlacesAsync_WhenQueryMatchesPlaceName_ShouldReturnPlaceDetails()
        {
            // Act
            var result = await _sut.SearchPlacesAsync(new PlaceSearchCommand { Query = "Kra" });

            // Assert
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(result.Data!.Count).IsEqualTo(1);
            await Assert.That(result.Data[0].Name).IsEqualTo("Kraków");
            await Assert.That(result.Data[0].CountryName).IsEqualTo("Poland");
            await Assert.That(result.Data[0].CountryCode).IsEqualTo("PL");
            await Assert.That(result.Data[0].Latitude).IsEqualTo(50.06);
            await Assert.That(result.Data[0].Longitude).IsEqualTo(19.94);
        }

        [Test]
        public async Task SearchPlacesAsync_ShouldReturnCatalogPlaceForAccentlessQueryAndIgnoreWildcardsAndNonCatalogPlaces()
        {
            // Arrange
            var privatePlace = new Place
            {
                Name = "Kraków prywatne",
                CountryId = _poland.Id,
                IsCatalogPlace = false,
                OsmId = 987654321L,
                Location = new Point(19.95, 50.07) { SRID = GeoConst.SRID }
            };

            _context.Places.Add(privatePlace);
            await _context.SaveChangesAsync();

            // Act
            var accentlessResult = await _sut.SearchPlacesAsync(
                new PlaceSearchCommand { Query = "Krakow" });

            var wildcardResult = await _sut.SearchPlacesAsync(
                new PlaceSearchCommand { Query = "%%" });

            // Assert
            await Assert.That(accentlessResult.Data!.Count).IsEqualTo(1);
            await Assert.That(accentlessResult.Data[0].Id).IsEqualTo(_krakow.Id);
            await Assert.That(wildcardResult.Data).IsEmpty();
        }
        #endregion

        #region ResolvePlaceAsync
        [Test]
        public async Task ResolvePlaceAsync_WhenPlaceDoesNotExist_ShouldCreateNonCatalogPlaceAndReturn201()
        {
            // Arrange
            var command = CreateResolveCommand(
                osmId: 240109189L,
                name: "Zakopane",
                countryCode: "PL",
                longitude: 19.9496,
                latitude: 49.2992);

            // Act
            var result = await _sut.ResolvePlaceAsync(command);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(result.Data!.Name).IsEqualTo("Zakopane");
            await Assert.That(result.Data.CountryCode).IsEqualTo("PL");
            await Assert.That(result.Data.CountryName).IsEqualTo("Poland");
            await Assert.That(result.Data.Latitude).IsEqualTo(49.2992);
            await Assert.That(result.Data.Longitude).IsEqualTo(19.9496);

            var stored = await _context.Places
                .AsNoTracking()
                .SingleAsync(p => p.Id == result.Data.Id);

            await Assert.That(stored.IsCatalogPlace).IsFalse();
            await Assert.That(stored.OsmId).IsEqualTo(240109189L);
            await Assert.That(stored.CountryId).IsEqualTo(_poland.Id);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenOsmIdAlreadyExists_ShouldBeIdempotentAndReturn200WithoutDuplicates()
        {
            // Arrange
            var firstCommand = CreateResolveCommand(osmId: 555666777L, name: "Gdańsk");
            var firstResult = await _sut.ResolvePlaceAsync(firstCommand);

            var secondCommand = CreateResolveCommand(osmId: 555666777L, name: "Danzig");

            // Act
            var secondResult = await _sut.ResolvePlaceAsync(secondCommand);

            // Assert
            await Assert.That(secondResult.IsSuccess).IsTrue();
            await Assert.That(secondResult.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(secondResult.Data!.Id).IsEqualTo(firstResult.Data!.Id);
            await Assert.That(secondResult.Data.Name).IsEqualTo("Gdańsk");

            var count = await _context.Places.CountAsync(p => p.OsmId == 555666777L);
            await Assert.That(count).IsEqualTo(1);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenCountryCodeDoesNotMatch_ShouldFallbackToSpatialBoundaryLookup()
        {
            // Arrange 
            var command = CreateResolveCommand(
                osmId: 888999000L,
                name: "Colosseo",
                countryCode: "XX",
                longitude: 12.4922,
                latitude: 41.8902);

            // Act
            var result = await _sut.ResolvePlaceAsync(command);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue().Because(result.Message ?? "no message");
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(result.Data!.CountryCode).IsEqualTo("IT");
            await Assert.That(result.Data.CountryName).IsEqualTo("Italy");
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenCountryCannotBeResolved_ShouldReturn400Failure()
        {
            // Arrange 
            var command = CreateResolveCommand(
                osmId: 111222333L,
                name: "Atlantis",
                countryCode: "ZZ",
                longitude: -30.0,
                latitude: 30.0);

            // Act
            var result = await _sut.ResolvePlaceAsync(command);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.TripPointInvalid);
        }
        #endregion

        #region Validator
        [Test]
        public async Task ResolvePlaceRequestValidator_WhenCoordinatesAreZeroZeroOrMissing_ShouldFailValidation()
        {
            // Arrange
            var validator = new ResolvePlaceRequestValidator();

            var zeroZeroRequest = new ResolvePlaceRequest
            {
                OsmId = 12345,
                Name = "Null Island",
                Latitude = 0,
                Longitude = 0,
                CountryCode = "PL"
            };

            var missingCoordsRequest = new ResolvePlaceRequest
            {
                OsmId = 12345,
                Name = "Missing Coords",
                Latitude = null,
                Longitude = null,
                CountryCode = "PL"
            };

            // Act
            var zeroZeroResult = await validator.ValidateAsync(zeroZeroRequest);
            var missingResult = await validator.ValidateAsync(missingCoordsRequest);

            // Assert
            await Assert.That(zeroZeroResult.IsValid).IsFalse();
            await Assert.That(zeroZeroResult.Errors.Any(e => e.ErrorCode == ErrorCodes.TripPointInvalid)).IsTrue();

            await Assert.That(missingResult.IsValid).IsFalse();
            await Assert.That(missingResult.Errors.Count).IsEqualTo(2);
        }
        #endregion
    }
}