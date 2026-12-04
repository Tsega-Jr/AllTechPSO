using Microsoft.EntityFrameworkCore;
using Npgsql;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class ConfigurationVersionService(AdminDbContext db) : IConfigurationVersionService
{
    public async Task<IReadOnlyList<ConfigurationVersionDto>> ListAsync(string? configKey, Guid? merchantId, CancellationToken ct = default)
    {
        var query = db.ConfigurationVersions.AsNoTracking();
        if (configKey is not null) query = query.Where(c => c.ConfigKey == configKey);
        if (merchantId is not null) query = query.Where(c => c.MerchantId == merchantId);

        return await query
            .OrderBy(c => c.ConfigKey)
            .ThenByDescending(c => c.Version)
            .Select(c => ToDto(c))
            .ToListAsync(ct);
    }

    public async Task<ConfigurationVersionDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var cv = await db.ConfigurationVersions.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw NotFound(id);
        return ToDto(cv);
    }

    public async Task<ConfigurationVersionDto> CreateAsync(Guid actorId, CreateConfigurationVersionRequest request, CancellationToken ct = default)
    {
        var nextVersion = await db.ConfigurationVersions
            .Where(c => c.ConfigKey == request.ConfigKey && c.MerchantId == request.MerchantId)
            .MaxAsync(c => (int?)c.Version, ct) ?? 0;

        var cv = new ConfigurationVersion
        {
            ConfigKey = request.ConfigKey.Trim(),
            MerchantId = request.MerchantId,
            Version = nextVersion + 1,
            Value = request.Value,
            Status = "draft",
            CreatedBy = actorId
        };

        db.ConfigurationVersions.Add(cv);
        await SaveUniqueAsync(() => db.SaveChangesAsync(ct), "configuration.version_conflict", "A version conflict occurred. Please retry.");
        return ToDto(cv);
    }

    public async Task<ConfigurationVersionDto> ApproveAsync(Guid actorId, Guid id, ApproveConfigurationVersionRequest request, CancellationToken ct = default)
    {
        var cv = await db.ConfigurationVersions.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw NotFound(id);

        if (cv.Status != "draft" && cv.Status != "pending_approval")
            throw new DomainException(400, "configuration.invalid_state", $"Cannot approve a configuration in '{cv.Status}' state.");

        cv.Status = "active";
        cv.ApprovedBy = actorId;
        cv.ApprovedAtUtc = DateTime.UtcNow;
        cv.EffectiveFromUtc = request.EffectiveFromUtc ?? DateTime.UtcNow;
        cv.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(cv);
    }

    public async Task<ConfigurationVersionDto> RetireAsync(Guid actorId, Guid id, CancellationToken ct = default)
    {
        var cv = await db.ConfigurationVersions.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw NotFound(id);

        if (cv.Status == "retired")
            throw new DomainException(400, "configuration.already_retired", "Configuration version is already retired.");

        cv.Status = "retired";
        cv.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(cv);
    }

    private static ConfigurationVersionDto ToDto(ConfigurationVersion c)
        => new(c.Id, c.ConfigKey, c.MerchantId, c.Version, c.Value, c.Status,
               c.ApprovedBy, c.ApprovedAtUtc, c.EffectiveFromUtc, c.CreatedBy, c.CreatedAtUtc);

    private static async Task SaveUniqueAsync(Func<Task> save, string code, string message)
    {
        try { await save(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == "23505")
        { throw new DomainException(409, code, message); }
    }

    private static DomainException NotFound(Guid id)
        => new(404, "configuration.not_found", $"Configuration version '{id}' was not found.");
}
