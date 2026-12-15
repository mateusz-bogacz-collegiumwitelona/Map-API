using System.Linq.Expressions;
using Domain.Models;

namespace Services.QueryExtension
{
    internal static class TripQueryExtensions
    {
        internal static IQueryable<Trip> ApplyYearFilter(
            this IQueryable<Trip> query,
            int? year)
            => ApplyYearFilterCore(query, year, trip => trip.StartDate);

        internal static IQueryable<TripSegment> ApplyYearFilter(
            this IQueryable<TripSegment> query,
            int? year)
            => ApplyYearFilterCore(query, year, segment => segment.Trip.StartDate);

        private static IQueryable<T> ApplyYearFilterCore<T>(
            IQueryable<T> query,
            int? year,
            Expression<Func<T, DateTime>> startDateSelector)
        {
            if (!year.HasValue)
            {
                return query;
            }

            var (from, to) = YearRange(year.Value);

            var predicate = Expression.Lambda<Func<T, bool>>(
                Expression.AndAlso(
                    Expression.GreaterThanOrEqual(
                        startDateSelector.Body,
                        Expression.Constant(from)),
                    Expression.LessThan(
                        startDateSelector.Body,
                        Expression.Constant(to))),
                startDateSelector.Parameters);

            return query.Where(predicate);
        }

        private static (DateTime From, DateTime To) YearRange(int year)
        {
            var from = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);

            return (from, from.AddYears(1));
        }
    }
}
