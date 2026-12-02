using Domain.Const;
using Domain.Models;
using Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Services.QueryExtension
{
    internal static class AdminQueryExtension
    {
        internal static IQueryable<User> ApplyAdminRoleFilter(
            this IQueryable<User> query,
            AppDbContext context)
            => query.Where(user => context.UserRoles
                .Where(userRole => userRole.UserId == user.Id)
                .Join(
                    context.Roles,
                    userRole => userRole.RoleId,
                    role => role.Id,
                    (_, role) => role.Name)
                .Any(roleName => roleName == RolesConst.Admin));

        internal static IQueryable<User> ApplyAdminSearch(
            this IQueryable<User> query,
            string? search)
        {
            if (string.IsNullOrWhiteSpace(search))
            {
                return query;
            }

            var pattern = $"%{search.Trim()}%";

            return query.Where(user =>
                EF.Functions.ILike(
                    EF.Functions.Unaccent(user.FirstName),
                    EF.Functions.Unaccent(pattern))
                || EF.Functions.ILike(
                    EF.Functions.Unaccent(user.LastName),
                    EF.Functions.Unaccent(pattern))
                || (user.Email != null
                    && EF.Functions.ILike(
                        EF.Functions.Unaccent(user.Email),
                        EF.Functions.Unaccent(pattern))));
        }

        internal static IQueryable<User> ApplyAdminSorting(
            this IQueryable<User> query,
            string? sortBy,
            bool sortDescending)
            => sortBy?.ToLowerInvariant() switch
            {
                "firstname" => sortDescending
                    ? query.OrderByDescending(user => user.FirstName).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.FirstName).ThenBy(user => user.Id),

                "lastname" => sortDescending
                    ? query.OrderByDescending(user => user.LastName).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.LastName).ThenBy(user => user.Id),

                "email" => sortDescending
                    ? query.OrderByDescending(user => user.Email).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.Email).ThenBy(user => user.Id),

                _ => sortDescending
                    ? query.OrderByDescending(user => user.CreatedAt).ThenBy(user => user.Id)
                    : query.OrderBy(user => user.CreatedAt).ThenBy(user => user.Id)
            };
    }
}