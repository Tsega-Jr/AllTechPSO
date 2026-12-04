using AllTech.Shared.Http;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using AllTech.Identity.Infrastructure.Models;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Shared.Exceptions;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.Security;

namespace AllTech.Identity.Implementation.Services;

public class RoleService(IdentityDbContext db, IAuditService audit, IPermissionCache cache) : IRoleService
{
    public async Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken ct = default)
    {
        var roles = await db.Roles.AsNoTracking()
            .Include(r => r.UserRoles)
            .Include(r => r.RolePermissions)
            .OrderBy(r => r.IsSystem)
            .ThenBy(r => r.Name)
            .ToListAsync(ct);

        return roles.Select(ToRoleDto).ToList();
    }

    public async Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var role = await db.Roles.AsNoTracking()
            .Include(r => r.UserRoles)
            .Include(r => r.RolePermissions)
                .ThenInclude(rp => rp.Permission)
            .FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw NotFound(id);

        return new RoleDetailDto(
            role.Id,
            role.Name,
            role.Description,
            role.IsSystem,
            role.UserRoles.Count,
            role.RolePermissions.Select(rp => rp.PermissionId).ToList(),
            role.RolePermissions
                .Select(rp => new PermissionDto(rp.Permission.Id, rp.Permission.Code, rp.Permission.Module, rp.Permission.Description, rp.Permission.IsSystem))
                .OrderBy(p => p.Module)
                .ThenBy(p => p.Code)
                .ToList(),
            role.Scope,
            role.Code);
    }

    public async Task<RoleDetailDto> CreateAsync(Actor actor, CreateRoleRequest request, CancellationToken ct = default)
    {
        var name = RequireName(request.Name);
        if (await db.Roles.AnyAsync(r => r.Name.ToLower() == name.ToLower(), ct))
        {
            throw new DomainException(409, "role.name_exists", $"A role named '{name}' already exists.");
        }

        var role = new Role
        {
            Scope = "platform",
            Code = await CreateUniqueCodeAsync(name, ct),
            Name = name,
            Description = NormalizeDescription(request.Description),
            IsSystem = false
        };

        if (request.PermissionIds is { Count: > 0 })
        {
            await AddPermissionsAsync(role, request.PermissionIds, ct);
        }

        db.Roles.Add(role);
        await SaveUniqueAsync(
            () => db.SaveChangesAsync(ct),
            "role.conflict",
            $"A role named '{name}' or its generated code conflicts with an existing role.");

        cache.InvalidateAll();

        await audit.WriteAsync(
            "role.created",
            actor,
            role.Id,
            nameof(Role),
            $"Created role '{name}'.",
            ct: ct);

        return await GetAsync(role.Id, ct);
    }

    public async Task<RoleDetailDto> UpdateAsync(Actor actor, Guid id, UpdateRoleRequest request, CancellationToken ct = default)
    {
        var role = await db.Roles
            .Include(r => r.RolePermissions)
            .FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw NotFound(id);

        var name = RequireName(request.Name);

        if (role.IsSystem && !string.Equals(role.Name, name, StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException(400, "role.system_role", "Built-in system role names cannot be changed.");
        }

        if (await db.Roles.AnyAsync(r => r.Id != id && r.Name.ToLower() == name.ToLower(), ct))
        {
            throw new DomainException(409, "role.name_exists", $"A role named '{name}' already exists.");
        }

        role.Name = name;
        role.Description = NormalizeDescription(request.Description);
        role.UpdatedAtUtc = DateTime.UtcNow;

        if (request.PermissionIds is not null)
        {
            role.RolePermissions.Clear();
            if (request.PermissionIds.Count > 0)
            {
                await AddPermissionsAsync(role, request.PermissionIds, ct);
            }
        }

        await SaveUniqueAsync(
            () => db.SaveChangesAsync(ct),
            "role.conflict",
            $"A role named '{name}' or its generated code conflicts with an existing role.");

        cache.InvalidateAll();

        await audit.WriteAsync(
            "role.updated",
            actor,
            role.Id,
            nameof(Role),
            $"Updated role '{name}'.",
            ct: ct);

        return await GetAsync(role.Id, ct);
    }

    public async Task AssignPermissionsAsync(Actor actor, Guid id, AssignPermissionsRequest request, CancellationToken ct = default)
    {
        var role = await db.Roles
            .Include(r => r.RolePermissions)
            .FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw NotFound(id);

        role.RolePermissions.Clear();
        if (request.PermissionIds.Count > 0)
        {
            await AddPermissionsAsync(role, request.PermissionIds, ct);
        }

role.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        cache.InvalidateAll();

        await audit.WriteAsync(
            "role.permissions_changed",
            actor,
            role.Id,
            nameof(Role),
            $"Permissions for role '{role.Name}' updated.",
            ct: ct);
    }

    public async Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default)
    {
        var role = await db.Roles
            .Include(r => r.UserRoles)
            .FirstOrDefaultAsync(r => r.Id == id, ct) ?? throw NotFound(id);

        if (role.IsSystem)
        {
            throw new DomainException(400, "role.system_role", "Built-in system roles cannot be deleted.");
        }

        if (role.UserRoles.Count > 0)
        {
            throw new DomainException(
                409,
                "role.in_use",
                "Role is assigned to users. Remove the role from those users before deleting it.");
        }

var name = role.Name;
        db.Roles.Remove(role);
        await db.SaveChangesAsync(ct);

        cache.InvalidateAll();

        await audit.WriteAsync(
            "role.deleted",
            actor,
            role.Id,
            nameof(Role),
            $"Deleted role '{name}'.",
            ct: ct);
    }

    private async Task AddPermissionsAsync(Role role, IReadOnlyList<Guid> permissionIds, CancellationToken ct = default)
    {
        var distinct = permissionIds.Distinct().ToList();
        var existing = await db.Permissions
            .Where(p => distinct.Contains(p.Id))
            .Select(p => p.Id)
            .ToListAsync(ct);

        var missing = distinct.Except(existing).ToList();
        if (missing.Count > 0)
        {
            throw new DomainException(400, "permission.not_found", "One or more permissions do not exist.");
        }

        foreach (var permissionId in existing)
        {
            role.RolePermissions.Add(new RolePermission { RoleId = role.Id, PermissionId = permissionId });
        }
    }

    private static RoleDto ToRoleDto(Role role)
        => new(
            role.Id,
            role.Name,
            role.Description,
            role.IsSystem,
            role.UserRoles.Count,
            role.RolePermissions.Select(rp => rp.PermissionId).ToList(),
            role.Scope,
            role.Code);

    private static string RequireName(string? name)
    {
        var cleaned = ContentGuard.NormalizeText(name, 100);
        if (cleaned.Length is 0 or > 100)
        {
            throw new DomainException(400, "role.name_invalid", "A valid role name is required (max 100 characters).");
        }

        return cleaned;
    }

    private async Task<string> CreateUniqueCodeAsync(string name, CancellationToken ct)
    {
        var baseCode = Regex.Replace(name.ToLowerInvariant(), @"[^a-z0-9]+", "_").Trim('_');
        if (baseCode.Length == 0)
        {
            baseCode = "role";
        }

        baseCode = baseCode[..Math.Min(baseCode.Length, 100)];
        var code = baseCode;
        for (var suffix = 2;
             await db.Roles.AnyAsync(r => r.Scope == "platform" && r.Code.ToLower() == code, ct);
             suffix++)
        {
            var suffixText = $"_{suffix}";
            code = $"{baseCode[..Math.Min(baseCode.Length, 100 - suffixText.Length)]}{suffixText}";
        }

        return code;
    }

    private static string? NormalizeDescription(string? description)
    {
        var cleaned = ContentGuard.NormalizeText(description, 300);
        return cleaned.Length is 0 or > 300 ? null : cleaned;
    }

    private static async Task SaveUniqueAsync(Func<Task> save, string code, string message)
    {
        try
        {
            await save();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == "23505")
        {
            throw new DomainException(409, code, message);
        }
    }

    private static DomainException NotFound(Guid id)
        => new(404, "role.not_found", $"Role '{id}' was not found.");
}

public class PermissionService(IdentityDbContext db, IAuditService audit, IPermissionCache cache) : IPermissionService
{
    private static readonly Regex CodePattern = new(@"^[A-Za-z][A-Za-z0-9_]*(\.[A-Za-z][A-Za-z0-9_]*){1,4}$", RegexOptions.Compiled);

    public async Task<IReadOnlyList<PermissionDto>> ListAsync(CancellationToken ct = default)
    {
        return await db.Permissions.AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Code)
            .Select(p => new PermissionDto(p.Id, p.Code, p.Module, p.Description, p.IsSystem))
            .ToListAsync(ct);
    }

    public async Task<PermissionDto> CreateAsync(Actor actor, CreatePermissionRequest request, CancellationToken ct = default)
    {
        var code = RequireCode(request.Code);
        var module = RequireModule(request.Module);
        var description = NormalizeDescription(request.Description) ?? code;

        if (await db.Permissions.AnyAsync(p => p.Code.ToLower() == code.ToLower(), ct))
        {
            throw new DomainException(409, "permission.code_exists", $"A permission with code '{code}' already exists.");
        }

        var permission = new Permission
        {
            Code = code,
            Module = module,
            Description = description,
            IsSystem = false
        };

        db.Permissions.Add(permission);
        await SaveUniqueAsync(
            () => db.SaveChangesAsync(ct),
            "permission.code_exists",
            $"A permission with code '{code}' already exists.");

        cache.InvalidateAll();

        await audit.WriteAsync(
            "permission.created",
            actor,
            permission.Id,
            nameof(Permission),
            $"Created permission '{code}' ({module}).",
            ct: ct);

        return new PermissionDto(permission.Id, permission.Code, permission.Module, permission.Description, permission.IsSystem);
    }

    public async Task<PermissionDto> UpdateAsync(Actor actor, Guid id, UpdatePermissionRequest request, CancellationToken ct = default)
    {
        var permission = await db.Permissions.FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound(id);

        var code = RequireCode(request.Code);
        var module = RequireModule(request.Module);

        if (permission.IsSystem && (!string.Equals(permission.Code, code, StringComparison.OrdinalIgnoreCase) ||
                                    !string.Equals(permission.Module, module, StringComparison.OrdinalIgnoreCase)))
        {
            throw new DomainException(400, "permission.system_code", "The code and module of a built-in permission cannot be changed.");
        }

        if (await db.Permissions.AnyAsync(p => p.Id != id && p.Code.ToLower() == code.ToLower(), ct))
        {
            throw new DomainException(409, "permission.code_exists", $"A permission with code '{code}' already exists.");
        }

        permission.Code = code;
        permission.Module = module;
        permission.Description = NormalizeDescription(request.Description) ?? permission.Description;
        permission.UpdatedAtUtc = DateTime.UtcNow;

        await SaveUniqueAsync(
            () => db.SaveChangesAsync(ct),
            "permission.code_exists",
            $"A permission with code '{code}' already exists.");

        cache.InvalidateAll();

        await audit.WriteAsync(
            "permission.updated",
            actor,
            permission.Id,
            nameof(Permission),
            $"Updated permission '{code}'.",
            ct: ct);

        return new PermissionDto(permission.Id, permission.Code, permission.Module, permission.Description, permission.IsSystem);
    }

    public async Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default)
    {
        var permission = await db.Permissions
            .Include(p => p.RolePermissions)
            .FirstOrDefaultAsync(p => p.Id == id, ct) ?? throw NotFound(id);

        if (permission.IsSystem)
        {
            throw new DomainException(400, "permission.system_code", "Built-in system permissions cannot be deleted.");
        }

        if (permission.RolePermissions.Count > 0)
        {
            throw new DomainException(
                409,
                "permission.in_use",
                "Permission is assigned to roles. Remove it from those roles before deleting it.");
        }

        var code = permission.Code;
        db.Permissions.Remove(permission);
        await db.SaveChangesAsync(ct);

        cache.InvalidateAll();

        await audit.WriteAsync(
            "permission.deleted",
            actor,
            id,
            nameof(Permission),
            $"Deleted permission '{code}'.",
            ct: ct);
    }

    private static string RequireCode(string? code)
    {
        var value = code?.Trim() ?? string.Empty;
        if (value.Length is 0 or > 100 || !CodePattern.IsMatch(value))
        {
            throw new DomainException(
                400,
                "permission.code_invalid",
                "Permission codes must be dotted identifiers like 'orders.export.csv' (max 100 characters).");
        }

        return value;
    }

    private static string RequireModule(string? module)
    {
        var value = module?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Length is 0 or > 60 || value.Any(char.IsWhiteSpace))
        {
            throw new DomainException(400, "permission.module_invalid", "A single-word module name is required (max 60 characters).");
        }

        return value;
    }

    private static string? NormalizeDescription(string? description)
    {
        var value = description?.Trim() ?? string.Empty;
        return value.Length is 0 or > 300 ? null : value;
    }

    private static async Task SaveUniqueAsync(Func<Task> save, string code, string message)
    {
        try
        {
            await save();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == "23505")
        {
            throw new DomainException(409, code, message);
        }
    }

    private static DomainException NotFound(Guid id)
        => new(404, "permission.not_found", $"Permission '{id}' was not found.");
}