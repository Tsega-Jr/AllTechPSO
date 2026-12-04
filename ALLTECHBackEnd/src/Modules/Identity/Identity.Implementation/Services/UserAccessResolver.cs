using AllTech.Shared.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Identity.Infrastructure.DataContexts;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// Resolves the effective roles and permission codes for a user.
/// Used by authentication, user detail and token issuance.
/// </summary>
public static class UserAccessResolver
{
    public const string SuperAdminRoleName = "Super Admin";

    public static async Task<(List<string> Roles, List<string> Permissions)> ResolveAsync(
        IdentityDbContext db,
        Guid userId,
        CancellationToken ct = default)
    {
        var user = await db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
            .FirstOrDefaultAsync(ct);

        if (user is null)
        {
            return ([], []);
        }

        var roles = user.UserRoles
            .Select(ur => ur.Role.Name)
            .Distinct()
            .ToList();

        var permissions = user.UserRoles
            .SelectMany(ur => ur.Role.RolePermissions)
            .Select(rp => rp.Permission.Code)
            .Distinct()
            .ToList();

        return (roles, permissions);
    }

    /// <summary>True when the given user is the last active holder of the Super Admin role.</summary>
    public static async Task<bool> IsLastActiveSuperAdminAsync(
        IdentityDbContext db,
        Guid userId,
        CancellationToken ct = default)
    {
        var superAdminRoleId = await db.Roles
            .Where(r => r.Name == SuperAdminRoleName)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);

        if (superAdminRoleId is null)
        {
            return false;
        }

        var holderCount = await db.Users
            .Where(u =>
                u.Id == userId &&
                u.Status == AllTech.Identity.Infrastructure.Enums.UserStatus.Active &&
                u.UserRoles.Any(ur => ur.RoleId == superAdminRoleId.Value))
            .LongCountAsync(ct);

        if (holderCount == 0)
        {
            return false;
        }

        var otherSuperAdmins = await db.Users
            .Where(u =>
                u.Id != userId &&
                u.Status == AllTech.Identity.Infrastructure.Enums.UserStatus.Active &&
                u.UserRoles.Any(ur => ur.RoleId == superAdminRoleId.Value))
            .LongCountAsync(ct);

        return otherSuperAdmins == 0;
    }
}