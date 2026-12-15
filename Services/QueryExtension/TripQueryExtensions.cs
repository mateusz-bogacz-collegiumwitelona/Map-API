using Domain.Models;

namespace Services.QueryExtension
{
    internal static class TripQueryExtensions
    {
        internal static IQueryable<Trip> ApplyYearFilter(
            this IQueryable<Trip> query,
            int? year)
        {
            if (!year.HasValue)
            {
                return query;
            }

            var (from, to) = YearRange(year.Value);

            return query.Where(trip => trip.StartDate >= from && trip.StartDate < to);
        }

        internal static IQueryable<TripSegment> ApplyYearFilter(
            this IQueryable<TripSegment> query,
            int? year)
        {
            if (!year.HasValue)
            {
                return query;
            }

            var (from, to) = YearRange(year.Value);

            return query.Where(segment => segment.Trip.StartDate >= from && segment.Trip.StartDate < to);
        }

        private static (DateTime From, DateTime To) YearRange(int year)
        {
            var from = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            return (from, from.AddYears(1));
        }
    }
}
