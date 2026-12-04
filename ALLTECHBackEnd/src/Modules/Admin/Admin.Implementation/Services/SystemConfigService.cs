using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class SystemConfigService(AdminDbContext db) : ISystemConfigService
{
    public async Task<IReadOnlyList<SystemSettingDto>> ListAsync(string? module = null, CancellationToken ct = default)
    {
        var query = db.SystemSettings.AsNoTracking().OrderBy(s => s.Key);
        if (module is not null)
            return await query.Where(s => s.Module == module).Select(s => ToDto(s)).ToListAsync(ct);
        return await query.Select(s => ToDto(s)).ToListAsync(ct);
    }

    public async Task<SystemSettingDto?> GetAsync(string key, CancellationToken ct = default)
    {
        var setting = await db.SystemSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct);
        return setting is null ? null : ToDto(setting);
    }

    public async Task<IReadOnlyList<SystemSettingDto>> ListRawAsync(
        string? module = null,
        string? prefix = null,
        CancellationToken ct = default)
    {
        var query = db.SystemSettings.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(module))
            query = query.Where(s => s.Module == module);
        if (!string.IsNullOrWhiteSpace(prefix))
            query = query.Where(s => s.Key.StartsWith(prefix));

        var rows = await query.OrderBy(s => s.Key).ToListAsync(ct);
        return rows.Select(ToRawDto).ToList();
    }

    public async Task<SystemSettingDto?> GetRawAsync(string key, CancellationToken ct = default)
    {
        var setting = await db.SystemSettings.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Key == key, ct);
        return setting is null ? null : ToRawDto(setting);
    }

    public async Task<SystemSettingDto> UpsertAsync(string key, string value, string? description, string? module, bool? isSensitive, Guid? updatedBy, CancellationToken ct = default)
    {
        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct);
        if (setting is null)
        {
            setting = new SystemSetting { Key = key };
            db.SystemSettings.Add(setting);
        }

        var keepExistingValue = !string.IsNullOrWhiteSpace(setting.Value)
            && (string.IsNullOrWhiteSpace(value) || value.Trim() == "***");
        if (!keepExistingValue)
        {
            if (string.IsNullOrWhiteSpace(value))
                throw new DomainException(400, "system_setting.value_required", "Setting value is required.");
            setting.Value = NormalizeJsonValue(value);
        }

        if (description is not null) setting.Description = description;
        if (module is not null) setting.Module = module;
        if (isSensitive is not null) setting.IsSensitive = isSensitive.Value;
        setting.UpdatedAtUtc = DateTime.UtcNow;
        setting.UpdatedBy = updatedBy;

        await db.SaveChangesAsync(ct);
        return ToDto(setting);
    }

    public async Task DeleteAsync(string key, CancellationToken ct = default)
    {
        var setting = await db.SystemSettings.FirstOrDefaultAsync(s => s.Key == key, ct)
            ?? throw new DomainException(404, "system_setting.not_found", $"Setting '{key}' was not found.");
        db.SystemSettings.Remove(setting);
        await db.SaveChangesAsync(ct);
    }

    private static SystemSettingDto ToDto(SystemSetting s)
        => new(s.Key, s.IsSensitive ? "***" : s.Value, s.Description, s.Module, s.IsSensitive, s.UpdatedAtUtc, s.UpdatedBy);

    private static SystemSettingDto ToRawDto(SystemSetting s)
        => new(s.Key, s.Value, s.Description, s.Module, s.IsSensitive, s.UpdatedAtUtc, s.UpdatedBy);

    private static string NormalizeJsonValue(string value)
    {
        var trimmed = value.Trim();
        try
        {
            using var _ = JsonDocument.Parse(trimmed);
            return trimmed;
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(trimmed);
        }
    }
}