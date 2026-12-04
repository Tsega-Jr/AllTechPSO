using AllTech.Shared.Http;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Enums;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Shared.Exceptions;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.Security;

namespace AllTech.Identity.Implementation.Services;

public class UserService(
    IdentityDbContext db,
    IPasswordHasher passwordHasher,
    IAuditService audit,
    IPermissionCache cache) : IUserService
{
    public async Task<PagedResult<UserDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        Guid? roleId,
        string? type,
        string? status,
        string? excludeType,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.Users.AsNoTracking();

if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(u => u.Phone.Contains(term) || u.Email!.Contains(term) || u.FullName.Contains(term));
        }

        if (roleId.HasValue)
        {
            query = query.Where(u => u.UserRoles.Any(ur => ur.RoleId == roleId.Value));
        }

        if (Enum.TryParse<UserType>(type, ignoreCase: true, out var parsedType))
        {
            query = query.Where(u => u.Type == parsedType);
        }

        if (Enum.TryParse<UserType>(excludeType, ignoreCase: true, out var parsedExcludedType))
        {
            query = query.Where(u => u.Type != parsedExcludedType);
        }

        if (Enum.TryParse<UserStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(u => u.Status == parsedStatus);
        }

        var total = await query.LongCountAsync(ct);

        var items = await query
            .OrderByDescending(u => u.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
.Select(u => new UserDto(
                u.Id,
                u.Phone,
                u.Email,
                u.FullName,
                u.Type,
                u.Status,
                u.CreatedAtUtc,
                u.CreatedByUserId,
                u.LastLoginAtUtc,
                u.MustChangePassword,
                u.UserRoles.Select(ur => ur.RoleId).ToList(),
                u.MfaEnabled))
            .ToListAsync(ct);

        return new PagedResult<UserDto>(page, pageSize, (int)total, (int)Math.Ceiling(total / (double)pageSize), items);
    }

    public async Task<UserDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        return await LoadDetailAsync(id, ct) ?? throw NotFound(id);
    }

public async Task<UserDetailDto> CreateAsync(Actor actor, CreateUserRequest request, CancellationToken ct = default)
    {
        var phone = PhoneRules.RequireValid(request.Phone);
        var email = NormalizeOptionalEmail(request.Email);
        var fullName = RequireFullName(request.FullName);
        PasswordPolicy.EnsureValid(request.Password);

        if (await db.Users.AnyAsync(u => u.Phone == phone, ct))
        {
            throw new DomainException(409, "user.phone_exists", "A user with this phone number already exists.");
        }

        if (email is not null && await db.Users.AnyAsync(u => u.Email == email, ct))
        {
            throw new DomainException(409, "user.email_exists", "A user with this email already exists.");
        }

        var roleIds = await ResolveRequiredRolesAsync(request.RoleIds, ct);
        await EnsureCanGrantSuperAdminAsync(actor, roleIds, ct);

        var user = new User
        {
            Phone = phone,
            Email = email,
            FullName = fullName,
            Type = request.Type,
            Status = request.Status,
            PasswordHash = passwordHasher.Hash(request.Password),
            CreatedByUserId = actor.UserId
        };

        foreach (var roleId in roleIds)
        {
            user.UserRoles.Add(new UserRole { RoleId = roleId });
        }

db.Users.Add(user);
        await SaveUniqueAsync(() => db.SaveChangesAsync(ct), "user.phone_exists", "A user with this phone number already exists.");

        cache.InvalidateUser(user.Id);

        await audit.WriteAsync(
            "user.created",
            actor,
            user.Id,
            nameof(User),
            $"Created user {phone} ({request.Type}).",
            ct: ct);

        return await GetAsync(user.Id, ct);
    }

    public async Task<UserDetailDto> UpdateAsync(Actor actor, Guid id, UpdateUserRequest request, CancellationToken ct = default)
    {
        var user = await LoadDetailForUpdateAsync(id, actor, ct) ?? throw NotFound(id);

        await EnsureActorMayManageTargetAsync(actor, user, ct);

        if (user.Id == actor.UserId && request.Status != UserStatus.Active)
        {
            throw new DomainException(400, "user.self_status", "You cannot suspend or deactivate your own account.");
        }

var phone = PhoneRules.RequireValid(request.Phone);
        var email = NormalizeOptionalEmail(request.Email);
        var fullName = RequireFullName(request.FullName);

        if (await db.Users.AnyAsync(u => u.Phone == phone && u.Id != id, ct))
        {
            throw new DomainException(409, "user.phone_exists", "A user with this phone number already exists.");
        }

        if (email is not null && await db.Users.AnyAsync(u => u.Email == email && u.Id != id, ct))
        {
            throw new DomainException(409, "user.email_exists", "A user with this email already exists.");
        }

        if (request.RoleIds is not null)
        {
            var roleIds = await ResolveRequiredRolesAsync(request.RoleIds, ct);
            await EnsureCanGrantSuperAdminAsync(actor, roleIds, ct);

            if (user.Id == actor.UserId && !roleIds.Intersect(user.UserRoles.Select(ur => ur.RoleId)).Any())
            {
                throw new DomainException(400, "user.self_roles", "You cannot remove all of your own roles.");
            }

            var isLastSuperAdmin = await UserAccessResolver.IsLastActiveSuperAdminAsync(db, user.Id, ct);
            var losingSuperAdmin = !roleIds.Contains(
                await SuperAdminRoleIdAsync(ct) ?? Guid.Empty);

            if (isLastSuperAdmin && losingSuperAdmin)
            {
                throw new DomainException(
                    400,
                    "user.last_super_admin",
                    "This is the last active Super Admin. Assign the role to another user before removing it.");
            }

            ReplaceRoles(user, roleIds);
        }

user.Phone = phone;
        user.Email = email;
        user.FullName = fullName;
        user.Type = request.Type;
        user.Status = request.Status;
        user.UpdatedAtUtc = DateTime.UtcNow;

await db.SaveChangesAsync(ct);

        cache.InvalidateUser(user.Id);

        await audit.WriteAsync(
            "user.updated",
            actor,
            user.Id,
            nameof(User),
            $"Updated user {phone}.",
            ct: ct);

        return await GetAsync(user.Id, ct);
    }

    public async Task ResetPasswordAsync(Actor actor, Guid id, ResetPasswordRequest request, CancellationToken ct = default)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFound(id);

        await EnsureActorMayManageTargetAsync(actor, user, ct);

        PasswordPolicy.EnsureValid(request.NewPassword);

        user.PasswordHash = passwordHasher.Hash(request.NewPassword);
        user.MustChangePassword = true;
        user.FailedLoginAttempts = 0;
        user.LockedUntilUtc = null;
        user.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

await audit.WriteAsync(
            "user.password_reset",
            actor,
            user.Id,
            nameof(User),
            $"Password reset for {user.Phone} by admin.",
            ct: ct);
    }

    public async Task AssignRolesAsync(Actor actor, Guid id, AssignRolesRequest request, CancellationToken ct = default)
    {
        var user = await LoadDetailForUpdateAsync(id, actor, ct) ?? throw NotFound(id);

        await EnsureActorMayManageTargetAsync(actor, user, ct);

        var roleIds = await ResolveRequiredRolesAsync(request.RoleIds, ct);
        await EnsureCanGrantSuperAdminAsync(actor, roleIds, ct);

        if (user.Id == actor.UserId && !roleIds.Select(r => r).Intersect(user.UserRoles.Select(ur => ur.RoleId)).Any())
        {
            throw new DomainException(400, "user.self_roles", "You cannot remove all of your own roles.");
        }

        var isLastSuperAdmin = await UserAccessResolver.IsLastActiveSuperAdminAsync(db, user.Id, ct);
        var losingSuperAdmin = !roleIds.Contains(await SuperAdminRoleIdAsync(ct) ?? Guid.Empty);
        if (isLastSuperAdmin && losingSuperAdmin)
        {
            throw new DomainException(
                400,
                "user.last_super_admin",
                "This is the last active Super Admin. Assign the role to another user before removing it.");
        }

ReplaceRoles(user, roleIds);
        user.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);

        cache.InvalidateUser(user.Id);

await audit.WriteAsync(
            "user.roles_assigned",
            actor,
            user.Id,
            nameof(User),
            $"Roles for {user.Phone} set to: {string.Join(", ", roleIds)}.",
            ct: ct);
    }

    public async Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default)
    {
        if (id == actor.UserId)
        {
            throw new DomainException(400, "user.self_delete", "You cannot delete your own account.");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFound(id);

        await EnsureActorMayManageTargetAsync(actor, user, ct);

        if (await UserAccessResolver.IsLastActiveSuperAdminAsync(db, user.Id, ct))
        {
            throw new DomainException(
                400,
                "user.last_super_admin",
                "This is the last active Super Admin and cannot be deleted.");
        }

var identifier = user.Phone;
        db.Users.Remove(user);
        await db.SaveChangesAsync(ct);

        cache.InvalidateUser(id);

        await audit.WriteAsync(
            "user.deleted",
            actor,
            id,
            nameof(User),
            $"Deleted user {identifier}.",
            ct: ct);
    }

    private async Task<UserDetailDto?> LoadDetailAsync(Guid id, CancellationToken ct = default)
    {
        // Load the user with roles and permissions — no cyclic include.
        var user = await db.Users.AsNoTracking()
            .Include(u => u.UserRoles)
                .ThenInclude(ur => ur.Role)
                    .ThenInclude(r => r.RolePermissions)
                        .ThenInclude(rp => rp.Permission)
            .FirstOrDefaultAsync(u => u.Id == id, ct);

        if (user is null) return null;

        // Fetch member-count per role in a single query instead of navigating back
        // through Role.UserRoles (which would form a cycle with AsNoTracking).
        var roleIds = user.UserRoles.Select(ur => ur.RoleId).ToList();
        var memberCounts = await db.UserRoles
            .Where(ur => roleIds.Contains(ur.RoleId))
            .GroupBy(ur => ur.RoleId)
            .Select(g => new { RoleId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.RoleId, x => x.Count, ct);

        return MapDetail(user, memberCounts);
    }

    private static UserDetailDto MapDetail(User user, Dictionary<Guid, int> memberCounts)
    {
        var roles = user.UserRoles
            .Select(ur => new RoleDto(
                ur.Role.Id,
                ur.Role.Name,
                ur.Role.Description,
                ur.Role.IsSystem,
                memberCounts.GetValueOrDefault(ur.Role.Id, 0),
                ur.Role.RolePermissions.Select(rp => rp.PermissionId).ToList()))
            .OrderByDescending(r => r.IsSystem)
            .ThenBy(r => r.Name)
            .ToList();

        var permissions = user.UserRoles
            .SelectMany(ur => ur.Role.RolePermissions)
            .Select(rp => rp.Permission.Code)
            .Distinct()
            .OrderBy(p => p)
            .ToList();

        return new UserDetailDto(
            user.Id,
            user.Phone,
            user.Email,
            user.FullName,
            user.Type,
            user.Status,
            user.CreatedAtUtc,
            user.CreatedByUserId,
            user.LastLoginAtUtc,
            user.LastLoginIp,
            user.MustChangePassword,
            roles,
            permissions,
            user.MfaEnabled);
    }

    private async Task<User?> LoadDetailForUpdateAsync(Guid id, Actor actor, CancellationToken ct = default)
    {
        return await db.Users
            .Include(u => u.UserRoles)
            .FirstOrDefaultAsync(u => u.Id == id, ct);
    }

    private async Task<IReadOnlyList<Guid>> ResolveRequiredRolesAsync(IReadOnlyList<Guid>? roleIds, CancellationToken ct = default)
    {
        if (roleIds is null || roleIds.Count == 0)
        {
            throw new DomainException(400, "user.roles_required", "At least one role is required.");
        }

        var distinct = roleIds.Distinct().ToList();
        var existing = await db.Roles
            .Where(r => distinct.Contains(r.Id))
            .Select(r => r.Id)
            .ToListAsync(ct);

        var missing = distinct.Except(existing).ToList();
        if (missing.Count > 0)
        {
            throw new DomainException(400, "role.not_found", $"One or more roles do not exist.");
        }

        return distinct;
    }

    private void ReplaceRoles(User user, IReadOnlyList<Guid> roleIds)
    {
        // Explicitly remove old rows so EF Core issues DELETE statements.
        // Calling Clear() on the navigation collection alone is NOT enough for
        // independent join-table entities — it only removes them from memory.
        db.UserRoles.RemoveRange(user.UserRoles);

        foreach (var roleId in roleIds)
        {
            user.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roleId });
        }
    }

    private async Task<Guid?> SuperAdminRoleIdAsync(CancellationToken ct = default)
    {
        return await db.Roles
            .Where(r => r.Name == UserAccessResolver.SuperAdminRoleName)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(ct);
    }

/// <summary>Email is optional; returns null when empty, otherwise a validated lowercased value.</summary>
    private static string? NormalizeOptionalEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
        }

        var normalized = email.Trim().ToLowerInvariant();
        if (normalized.Length > 320 || !new EmailAddressAttribute().IsValid(normalized))
        {
            throw new DomainException(400, "user.email_invalid", "A valid email address is required when provided.");
        }

        return normalized;
    }

    private static string RequireFullName(string? fullName)
    {
        var cleaned = ContentGuard.NormalizeText(fullName, 200);
        if (cleaned.Length is 0 or > 200)
        {
            throw new DomainException(400, "user.name_invalid", "A valid full name is required (max 200 characters).");
        }

        return cleaned;
    }

    /// <summary>Only a Super Admin can grant the Super Admin role to anyone (including themselves).</summary>
    private async Task EnsureCanGrantSuperAdminAsync(Actor actor, IReadOnlyList<Guid> roleIds, CancellationToken ct = default)
    {
        var superAdminRoleId = await SuperAdminRoleIdAsync(ct);
        if (superAdminRoleId is not null &&
            roleIds.Contains(superAdminRoleId.Value) &&
            !await HasSuperAdminRoleAsync(actor.UserId, ct))
        {
            throw new DomainException(403, "user.superadmin_required", "Only Super Admins can grant the Super Admin role.");
        }
    }

    /// <summary>
    /// Blocks privilege escalation: non-Super-Admin actors cannot edit roles, reset
    /// passwords, change status of, or delete an account that holds the Super Admin role.
    /// </summary>
    private async Task EnsureActorMayManageTargetAsync(Actor actor, User target, CancellationToken ct = default)
    {
        if (actor.UserId == target.Id)
        {
            return;
        }

        if (await HasSuperAdminRoleAsync(target.Id, ct) && !await HasSuperAdminRoleAsync(actor.UserId, ct))
        {
            throw new DomainException(403, "user.superadmin_required", "Only Super Admins can manage Super Admin accounts.");
        }
    }

    public async Task ResetMfaAsync(Actor actor, Guid id, CancellationToken ct = default)
    {
        if (actor.UserId == id)
        {
            throw new DomainException(400, "user.mfa_reset_self",
                "Use your own security settings to change your two-factor authentication.");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct) ?? throw NotFound(id);
        await EnsureActorMayManageTargetAsync(actor, user, ct);

        if (!user.MfaEnabled && user.MfaPendingSecretProtected is null)
        {
            throw new DomainException(409, "user.mfa_not_enabled", "This user does not have two-factor authentication on.");
        }

        MfaService.Clear(user);
        user.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync("users.mfa_reset", actor, user.Id, nameof(User),
            $"Two-factor authentication reset for '{user.Phone}' by an administrator.", ct: ct);
    }

    private async Task<bool> HasSuperAdminRoleAsync(Guid userId, CancellationToken ct = default)
    {
        var superAdminRoleId = await SuperAdminRoleIdAsync(ct);
        if (superAdminRoleId is null)
        {
            return false;
        }

        return await db.Users.AnyAsync(
            u => u.Id == userId && u.UserRoles.Any(ur => ur.RoleId == superAdminRoleId.Value),
            ct);
    }

    private static async Task SaveUniqueAsync(Func<Task> save, string code, string message)
    {
        try
        {
            await save();
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            throw new DomainException(409, code, message);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException pg && pg.SqlState == "23505";

    private static DomainException NotFound(Guid id)
        => new(404, "user.not_found", $"User '{id}' was not found.");
}