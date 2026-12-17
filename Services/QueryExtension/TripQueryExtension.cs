using Domain.Models;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace Services.QueryExtension
{
    internal static class TripQueryExtension
    {
        internal static IQueryable<Trip> ApplySearch(this IQueryable<Trip> query, string? search)
        {
            if (!string.IsNullOrWhiteSpace(search))
            {
                var terms = search.Split(' ', StringSplitOptions.RemoveEmptyEntries);

                foreach (var term in terms)
                {
                    var pattern = $"%{term}%";

                    query = query.Where(t =>
                        EF.Functions.ILike(EF.Functions.Unaccent(t.Title), EF.Functions.Unaccent(pattern)) ||
                        (t.Description != null && EF.Functions.ILike(EF.Functions.Unaccent(t.Description), EF.Functions.Unaccent(pattern))));
                }
            }

            return query;
        }

        public static IQueryable<Trip> ApplySorting(
            this IQueryable<Trip> query,
            string? sortBy,
            bool sortDescending) => sortBy?.ToLowerInvariant() switch
            {
                "startdate" => sortDescending
                    ? query.OrderByDescending(t => t.StartDate).ThenByDescending(t => t.Id)
                    : query.OrderBy(t => t.StartDate).ThenBy(t => t.Id),

                "enddate" => sortDescending
                    ? query.OrderByDescending(t => t.EndDate).ThenByDescending(t => t.Id)
                    : query.OrderBy(t => t.EndDate).ThenBy(t => t.Id),

                "title" => sortDescending
                    ? query.OrderByDescending(t => t.Title).ThenByDescending(t => t.Id)
                    : query.OrderBy(t => t.Title).ThenBy(t => t.Id),

                _ => sortDescending
                    ? query.OrderByDescending(t => t.StartDate).ThenByDescending(t => t.Id)
                    : query.OrderBy(t => t.StartDate).ThenBy(t => t.Id)
            };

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
