using Domain.Const;
using Domain.Models;
using Infrastructure;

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
    }
}