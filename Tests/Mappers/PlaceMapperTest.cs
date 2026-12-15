using Api.Mappers;
using Api.Request.Place;
using Domain.Const;

namespace Tests.Mappers
{
    public class PlaceMapperTest
    {
        private readonly PlaceMapper _mapper = new();

        #region MapSearch
        [Test]
        public async Task MapSearch_ShouldTrimQuery()
        {
            // Arrange
            var request = new PlaceSearchRequest
            {
                Query = "  Kraków  "
            };

            // Act
            var result = _mapper.MapSearch(request);

            // Assert
            await Assert.That(result.Query).IsEqualTo("Kraków");
        }
        #endregion

        #region MapResolve
        [Test]
        public async Task MapResolve_ShouldTrimNormalizePrefixAndCountryCodeAndMapCoordinatesWithSrid()
        {
            // Arrange
            var request = new ResolvePlaceRequest
            {
                OsmId = "  n:240109189  ",
                Name = "  Zakopane  ",
                CountryCode = "  pl ",
                Latitude = 49.2992,
                Longitude = 19.9496
            };

            // Act
            var result = _mapper.MapResolve(request);

            // Assert
            await Assert.That(result.OsmId).IsEqualTo("N:240109189");
            await Assert.That(result.Name).IsEqualTo("Zakopane");
            await Assert.That(result.CountryCode).IsEqualTo("PL");
            await Assert.That(result.Location.Y).IsEqualTo(49.2992);
            await Assert.That(result.Location.X).IsEqualTo(19.9496);
            await Assert.That(result.Location.SRID).IsEqualTo(GeoConst.SRID);
            await Assert.That(result.Location.Factory.SRID).IsEqualTo(GeoConst.SRID);
        }

        [Test]
        public async Task MapResolve_WhenCoordinatesAreNull_ShouldDefaultToZeroCoordinatesWithSrid()
        {
            // Arrange
            var request = new ResolvePlaceRequest
            {
                OsmId = "W:123456",
                Name = "Test",
                CountryCode = "de",
                Latitude = null,
                Longitude = null
            };

            // Act
            var result = _mapper.MapResolve(request);

            // Assert
            await Assert.That(result.OsmId).IsEqualTo("W:123456");
            await Assert.That(result.CountryCode).IsEqualTo("DE");
            await Assert.That(result.Location.Y).IsEqualTo(0d);
            await Assert.That(result.Location.X).IsEqualTo(0d);
            await Assert.That(result.Location.SRID).IsEqualTo(GeoConst.SRID);
        }
        #endregion
    }
}