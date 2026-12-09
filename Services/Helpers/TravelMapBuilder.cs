using Domain.Const;
using Domain.Enum;
using NetTopologySuite.Geometries;
using NetTopologySuite.Simplify;
using Services.Response.Trip;
using System;
using System.Collections.Generic;
using System.Text;

namespace Services.Helpers
{
    public sealed record TravelMapTripData(
        Guid TripId,
        string Title,
        DateTime StartDate,
        DateTime? EndDate,
        IReadOnlyList<TravelMapSegmentData> Segments);

    public sealed record TravelMapSegmentData(
        Guid SegmentId,
        int OrderIndex,
        TransportTypeEnum TransportType,
        decimal DistanceKm,
        bool IsFallbackRoute,
        Geometry Geometry,
        TravelMapPlaceData Origin,
        TravelMapPlaceData Destination);

    public sealed record TravelMapPlaceData(
        Guid PlaceId,
        string Name,
        Point Location,
        string CountryCode);

    public static class TravelMapBuilder
    {
        public static TravelMapResponse Build(
            IReadOnlyList<TravelMapTripData> trips,
            IReadOnlyDictionary<Guid, HashSet<string>> segmentTransitCountries)
        {
            if (trips.Count == 0)
            {
                return new TravelMapResponse
                {
                    VisitedCountries = [],
                    Trips = [],
                    Places = [],
                    Bounds = null
                };
            }

            var countryStats = new Dictionary<string, (int Count, DateTime First, DateTime Last)>(StringComparer.OrdinalIgnoreCase);
            var uniquePlaces = new Dictionary<Guid, TripPointResponse>();
            var envelope = new Envelope();
            var tripResponses = new List<TravelMapTripResponse>(trips.Count);

            foreach (var trip in trips)
            {
                var tripCountries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var segmentResponses = new List<TravelMapSegmentResponse>(trip.Segments.Count);

                foreach (var seg in trip.Segments)
                {
                    CollectSegmentCountries(seg, segmentTransitCountries, tripCountries);
                    RegisterPlace(uniquePlaces, envelope, seg.Origin);
                    RegisterPlace(uniquePlaces, envelope, seg.Destination);

                    segmentResponses.Add(MapSegment(seg, envelope));
                }

                UpdateCountryStats(countryStats, tripCountries, trip.StartDate, trip.EndDate ?? trip.StartDate);

                tripResponses.Add(new TravelMapTripResponse
                {
                    TripId = trip.TripId,
                    Title = trip.Title,
                    StartDate = trip.StartDate,
                    EndDate = trip.EndDate,
                    TotalDistanceKm = trip.Segments.Sum(s => s.DistanceKm),
                    Segments = segmentResponses
                });
            }

            return new TravelMapResponse
            {
                VisitedCountries = BuildCountryList(countryStats),
                Trips = tripResponses,
                Places = uniquePlaces.Values.ToList(),
                Bounds = BuildBounds(envelope)
            };
        }

        private static void CollectSegmentCountries(
            TravelMapSegmentData seg,
            IReadOnlyDictionary<Guid, HashSet<string>> segmentTransitCountries,
            HashSet<string> tripCountries)
        {
            tripCountries.Add(seg.Origin.CountryCode);
            tripCountries.Add(seg.Destination.CountryCode);

            if (segmentTransitCountries.TryGetValue(seg.SegmentId, out var transitCodes))
            {
                tripCountries.UnionWith(transitCodes);
            }
        }

        private static void RegisterPlace(
            Dictionary<Guid, TripPointResponse> uniquePlaces,
            Envelope envelope,
            TravelMapPlaceData place)
        {
            envelope.ExpandToInclude(place.Location.EnvelopeInternal);

            if (!uniquePlaces.ContainsKey(place.PlaceId))
            {
                uniquePlaces[place.PlaceId] = new TripPointResponse
                {
                    PlaceId = place.PlaceId,
                    Name = place.Name,
                    Latitude = place.Location.Y,
                    Longitude = place.Location.X
                };
            }
        }

        private static TravelMapSegmentResponse MapSegment(TravelMapSegmentData seg, Envelope envelope)
        {
            var simplified = DouglasPeuckerSimplifier.Simplify(
                seg.Geometry,
                GeoConst.RouteSimplificationToleranceDegrees);

            if (!simplified.IsEmpty)
            {
                envelope.ExpandToInclude(simplified.EnvelopeInternal);
            }

            return new TravelMapSegmentResponse
            {
                SegmentId = seg.SegmentId,
                OrderIndex = seg.OrderIndex,
                TransportType = seg.TransportType,
                IsFallbackRoute = seg.IsFallbackRoute,
                EncodedPolyline = PolylineEncoder.Encode(simplified)
            };
        }

        private static void UpdateCountryStats(
            Dictionary<string, (int Count, DateTime First, DateTime Last)> stats,
            HashSet<string> tripCountries,
            DateTime startDate,
            DateTime endDate)
        {
            foreach (var isoCode in tripCountries)
            {
                if (stats.TryGetValue(isoCode, out var current))
                {
                    stats[isoCode] = (
                        current.Count + 1,
                        startDate < current.First ? startDate : current.First,
                        endDate > current.Last ? endDate : current.Last);
                }
                else
                {
                    stats[isoCode] = (1, startDate, endDate);
                }
            }
        }

        private static List<TravelMapCountryResponse> BuildCountryList(
            Dictionary<string, (int Count, DateTime First, DateTime Last)> stats)
            => stats
                .Select(kvp => new TravelMapCountryResponse
                {
                    IsoCode = kvp.Key,
                    TripCount = kvp.Value.Count,
                    FirstVisitedAt = kvp.Value.First,
                    LastVisitedAt = kvp.Value.Last
                })
                .OrderByDescending(c => c.TripCount)
                .ThenBy(c => c.IsoCode)
                .ToList();

        private static MapBoundsResponse? BuildBounds(Envelope envelope)
            => envelope.IsNull
                ? null
                : new MapBoundsResponse
                {
                    MinLatitude = envelope.MinY,
                    MaxLatitude = envelope.MaxY,
                    MinLongitude = envelope.MinX,
                    MaxLongitude = envelope.MaxX
                };
    }
}
