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
            string osmId = "N:123456789",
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
                OsmId = "N:987654321",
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
                osmId: "N:240109189",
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
            await Assert.That(stored.OsmId).IsEqualTo("N:240109189");
            await Assert.That(stored.CountryId).IsEqualTo(_poland.Id);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenOsmIdAlreadyExists_ShouldBeIdempotentAndReturn200WithoutDuplicates()
        {
            // Arrange
            var firstCommand = CreateResolveCommand(osmId: "N:555666777", name: "Gdańsk");
            var firstResult = await _sut.ResolvePlaceAsync(firstCommand);

            var secondCommand = CreateResolveCommand(osmId: "N:555666777", name: "Danzig");

            // Act
            var secondResult = await _sut.ResolvePlaceAsync(secondCommand);

            // Assert
            await Assert.That(secondResult.IsSuccess).IsTrue();
            await Assert.That(secondResult.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(secondResult.Data!.Id).IsEqualTo(firstResult.Data!.Id);
            await Assert.That(secondResult.Data.Name).IsEqualTo("Gdańsk");

            var count = await _context.Places.CountAsync(p => p.OsmId == "N:555666777");
            await Assert.That(count).IsEqualTo(1);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenDifferentOsmTypesShareNumericId_ShouldCreateDistinctPlaces()
        {
            // Arrange
            var nodeCommand = CreateResolveCommand(osmId: "N:123", name: "Node Place");
            var wayCommand = CreateResolveCommand(osmId: "W:123", name: "Way Place");

            // Act
            var nodeResult = await _sut.ResolvePlaceAsync(nodeCommand);
            var wayResult = await _sut.ResolvePlaceAsync(wayCommand);

            // Assert
            await Assert.That(nodeResult.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(wayResult.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(nodeResult.Data!.Id).IsNotEqualTo(wayResult.Data!.Id);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenCountryCodeDoesNotMatch_ShouldFallbackToSpatialBoundaryLookup()
        {
            // Arrange 
            var command = CreateResolveCommand(
                osmId: "W:888999000",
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
                osmId: "R:111222333",
                name: "Atlantis",
                countryCode: "ZZ",
                longitude: -30.0,
                latitude: 30.0);

            // Act
            var result = await _sut.ResolvePlaceAsync(command);

            // Assert
            await Assert.That(result.IsSuccess).IsFalse();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
            await Assert.That(result.ErrorCode).IsEqualTo(ErrorCodes.PlaceCountryNotFound);
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenCountryCodeMatches_ShouldPreferCountryCodeOverBoundary()
        {
            // Arrange 
            var command = CreateResolveCommand(
                osmId: "N:777888999",
                name: "Hel Peninsula",
                countryCode: "PL",
                longitude: 18.8013,
                latitude: 55.6081);

            // Act
            var result = await _sut.ResolvePlaceAsync(command);

            // Assert
            await Assert.That(result.IsSuccess).IsTrue();
            await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status201Created);
            await Assert.That(result.Data!.CountryCode).IsEqualTo("PL");
            await Assert.That(result.Data.CountryName).IsEqualTo("Poland");
        }

        [Test]
        public async Task ResolvePlaceAsync_WhenCalledConcurrentlyWithSameOsmId_ShouldHandleUniqueConstraintAndReturnSinglePlace()
        {
            // Arrange
            var schemaConnectionString = $"{_connectionString};SearchPath={_currentSchema},public";

            var secondDbOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(schemaConnectionString, options => options.UseNetTopologySuite())
                .AddInterceptors(new SoftDeleteInterceptor())
                .Options;

            await using var secondContext = new AppDbContext(secondDbOptions);

            var secondService = new PlaceServices(
                secondContext,
                new LoggerFactory().CreateLogger<PlaceServices>(),
                new FakeCancellationTokenAccessor());

            var command = CreateResolveCommand(
                osmId: "N:444555666",
                name: "Sopot",
                countryCode: "PL",
                longitude: 18.5601,
                latitude: 54.4418);

            // Act
            var results = await Task.WhenAll(
                _sut.ResolvePlaceAsync(command),
                secondService.ResolvePlaceAsync(command));

            // Assert
            await Assert.That(results.All(r => r.IsSuccess)).IsTrue();
            await Assert.That(results.Count(r => r.StatusCode == StatusCodes.Status201Created)).IsEqualTo(1);
            await Assert.That(results.Count(r => r.StatusCode == StatusCodes.Status200OK)).IsEqualTo(1);
            await Assert.That(results[0].Data!.Id).IsEqualTo(results[1].Data!.Id);

            var storedCount = await _context.Places.CountAsync(p => p.OsmId == "N:444555666");
            await Assert.That(storedCount).IsEqualTo(1);
        }
        #endregion
    }
}