using Domain.Common;
using Domain.Const;
using Domain.Models;
using Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NetTopologySuite.Geometries;
using Services.Accessors.Interfaces;
using Services.Command.Place;
using Services.Interfaces;
using Services.QueryExtension;
using Services.Response.Place;

namespace Services.Services
{
    public sealed class PlaceServices : IPlaceServices
    {
        private const int MaxResults = 10;

        private readonly AppDbContext _context;
        private readonly ILogger<PlaceServices> _logger;
        private readonly ICancellationTokenAccessor _ctAccessor;
        private CancellationToken _ct => _ctAccessor.Token;


        public PlaceServices(
            AppDbContext context,
            ILogger<PlaceServices> logger,
            ICancellationTokenAccessor ctAccessor)
        {
            _context = context;
            _logger = logger;
            _ctAccessor = ctAccessor;
        }

        public async Task<Result<List<PlaceSearchResponse>>> SearchPlacesAsync(
        PlaceSearchCommand command)
        {
            var query = command.Query;
            var places = await _context.Places
                .AsNoTracking()
                .ApplySearch(query)
                .OrderBy(place => place.Name)
                .ThenBy(place => place.Country.Name)
                .Take(MaxResults)
                .Select(place => new PlaceSearchResponse
                {
                    Id = place.Id,
                    Name = place.Name,
                    CountryName = place.Country.Name,
                    CountryCode = place.Country.Code,
                    Latitude = place.Location.Y,
                    Longitude = place.Location.X
                })
                .ToListAsync(_ct);

            _logger.LogInformation(
                "Found {Count} places matching query {Query}",
                places.Count,
                query);

            return Result<List<PlaceSearchResponse>>.Success(
                message: "Place search completed successfully.",
                statusCode: StatusCodes.Status200OK,
                data: places);
        }

        public async Task<Result<PlaceSearchResponse>> ResolvePlaceAsync(ResolvePlaceCommand command)
        {
            var existing = await FindByOsmIdAsync(command.OsmId);

            if (existing is not null)
            {
                return Result<PlaceSearchResponse>.Success(
                    message: "Place resolved successfully.",
                    statusCode: StatusCodes.Status200OK,
                    data: existing);
            }

            if (await ResolveCountryAsync(command.CountryCode, command.Location) is not { } country)
            {
                _logger.LogWarning(
                    "Country not found for code {CountryCode} or location {Location}",
                    command.CountryCode,
                    command.Location);

                return Result<PlaceSearchResponse>.Failure(
                    message: $"Country '{command.CountryCode}' was not found.",
                    errorCode: ErrorCodes.TripPointInvalid,
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var place = new Place
            {
                Name = command.Name,
                IsCatalogPlace = false,
                OsmId = command.OsmId,
                CountryId = country.Id,
                Location = command.Location
            };

            _context.Places.Add(place);

            try
            {
                await _context.SaveChangesAsync(_ct);
            }
            catch (DbUpdateException)
            {
                _context.Entry(place).State = EntityState.Detached;

                var concurrent = await FindByOsmIdAsync(command.OsmId);

                if (concurrent is not null)
                {
                    return Result<PlaceSearchResponse>.Success(
                        message: "Place resolved successfully.",
                        statusCode: StatusCodes.Status200OK,
                        data: concurrent);
                }

                throw;
            }

            _logger.LogInformation(
                "Resolved and persisted new non-catalog place {PlaceId} (OsmId: {OsmId}, Country: {CountryCode})",
                place.Id,
                place.OsmId,
                country.Code);

            return Result<PlaceSearchResponse>.Success(
                message: "Place resolved successfully.",
                statusCode: StatusCodes.Status201Created,
                data: new PlaceSearchResponse
                {
                    Id = place.Id,
                    Name = place.Name,
                    CountryName = country.Name,
                    CountryCode = country.Code,
                    Latitude = place.Location.Y,
                    Longitude = place.Location.X
                });
        }

        private Task<PlaceSearchResponse?> FindByOsmIdAsync(long osmId)
        {
            return _context.Places
                .AsNoTracking()
                .Where(p => p.OsmId == osmId)
                .Select(p => new PlaceSearchResponse
                {
                    Id = p.Id,
                    Name = p.Name,
                    CountryName = p.Country.Name,
                    CountryCode = p.Country.Code,
                    Latitude = p.Location.Y,
                    Longitude = p.Location.X
                })
                .FirstOrDefaultAsync(_ct);
        }

        private async Task<(Guid Id, string Name, string Code)?> ResolveCountryAsync(string countryCode, Point location)
        {
            var byCode = await _context.Countries
                .AsNoTracking()
                .Where(c => c.Code == countryCode)
                .Select(c => new { c.Id, c.Name, c.Code })
                .FirstOrDefaultAsync(_ct);

            if (byCode is not null)
            {
                return (byCode.Id, byCode.Name, byCode.Code);
            }

            var byLocation = await _context.Countries
                .AsNoTracking()
                .Where(c => c.Boundary.Intersects((Geometry)location))
                .Select(c => new { c.Id, c.Name, c.Code })
                .FirstOrDefaultAsync(_ct);

            return byLocation is null
                ? null
                : (byLocation.Id, byLocation.Name, byLocation.Code);
        }
    }
}