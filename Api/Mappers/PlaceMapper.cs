using Api.Mappers.Helper;
using Api.Request.Place;
using Domain.Const;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Riok.Mapperly.Abstractions;
using Services.Command.Place;

namespace Api.Mappers
{
    [Mapper]
    public partial class PlaceMapper : BaseMapper
    {
        [MapProperty(
            nameof(PlaceSearchRequest.Query),
            nameof(PlaceSearchCommand.Query),
            Use = nameof(Trim))]
        public partial PlaceSearchCommand MapSearch(
            PlaceSearchRequest request);

        public ResolvePlaceCommand MapResolve(ResolvePlaceRequest request)
            => new ResolvePlaceCommand
            {
                OsmId = (Trim(request.OsmId) ?? string.Empty).ToUpperInvariant(),
                Name = Trim(request.Name) ?? string.Empty,
                CountryCode = (Trim(request.CountryCode) ?? string.Empty).ToUpperInvariant(),
                Location = GeometryFactory.CreatePoint(new Coordinate(
                    request.Longitude.GetValueOrDefault(),
                    request.Latitude.GetValueOrDefault()
                ))
            };

        private static readonly GeometryFactory GeometryFactory = NtsGeometryServices.Instance.CreateGeometryFactory(srid: GeoConst.SRID);
    }
}