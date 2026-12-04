using Microsoft.EntityFrameworkCore;
using Npgsql;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class FeatureFlagService(AdminDbContext db) : IFeatureFlagService
{
    public async Task<IReadOnlyList<FeatureFlagDto>> ListAsync(CancellationToken ct = default)
    {
        return await db.FeatureFlags.AsNoTracking()
            .OrderBy(f => f.Code)
            .Select(f => ToDto(f))
            .ToListAsync(ct);
    }

    public async Task<FeatureFlagDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var flag = await db.FeatureFlags.AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw NotFound(id);
        return ToDto(flag);
    }

    public async Task<FeatureFlagDto> CreateAsync(Guid actorId, CreateFeatureFlagRequest request, CancellationToken ct = default)
    {
        var flag = new FeatureFlag
        {
            Code = request.Code.Trim(),
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            DefaultEnabled = request.DefaultEnabled
        };

        db.FeatureFlags.Add(flag);
        await SaveUniqueAsync(() => db.SaveChangesAsync(ct), "feature_flag.code_exists", $"A feature flag with code '{flag.Code}' already exists.");
        return ToDto(flag);
    }

    public async Task<FeatureFlagDto> UpdateAsync(Guid actorId, Guid id, UpdateFeatureFlagRequest request, CancellationToken ct = default)
    {
        var flag = await db.FeatureFlags.FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw NotFound(id);

        flag.Name = request.Name.Trim();
        flag.Description = request.Description?.Trim();
        flag.DefaultEnabled = request.DefaultEnabled;
        flag.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(flag);
    }

    public async Task DeleteAsync(Guid actorId, Guid id, CancellationToken ct = default)
    {
        var flag = await db.FeatureFlags
            .Include(f => f.Overrides)
            .FirstOrDefaultAsync(f => f.Id == id, ct)
            ?? throw NotFound(id);

        db.FeatureFlags.Remove(flag);
        await db.SaveChangesAsync(ct);
    }

    public async Task<FeatureFlagOverrideDto> SetOverrideAsync(Guid actorId, Guid flagId, SetFeatureFlagOverrideRequest request, CancellationToken ct = default)
    {
        if (!await db.FeatureFlags.AnyAsync(f => f.Id == flagId, ct))
            throw NotFound(flagId);

        var existing = await db.FeatureFlagOverrides
            .FirstOrDefaultAsync(o => o.FlagId == flagId && o.MerchantId == request.MerchantId, ct);

        if (existing is null)
        {
            existing = new FeatureFlagOverride { FlagId = flagId, CreatedBy = actorId };
            db.FeatureFlagOverrides.Add(existing);
        }

        existing.MerchantId = request.MerchantId;
        existing.Enabled = request.Enabled;
        existing.EffectiveToUtc = request.EffectiveToUtc;
        existing.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToOverrideDto(existing);
    }

    public async Task DeleteOverrideAsync(Guid actorId, Guid overrideId, CancellationToken ct = default)
    {
        var o = await db.FeatureFlagOverrides.FirstOrDefaultAsync(x => x.Id == overrideId, ct)
            ?? throw new DomainException(404, "feature_flag_override.not_found", $"Override '{overrideId}' was not found.");
        db.FeatureFlagOverrides.Remove(o);
        await db.SaveChangesAsync(ct);
    }

    private static FeatureFlagDto ToDto(FeatureFlag f)
        => new(f.Id, f.Code, f.Name, f.Description, f.DefaultEnabled, f.CreatedAtUtc);

    private static FeatureFlagOverrideDto ToOverrideDto(FeatureFlagOverride o)
        => new(o.Id, o.FlagId, o.MerchantId, o.Enabled, o.EffectiveFromUtc, o.EffectiveToUtc);

    private static async Task SaveUniqueAsync(Func<Task> save, string code, string message)
    {
        try { await save(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == "23505")
        { throw new DomainException(409, code, message); }
    }

    private static DomainException NotFound(Guid id)
        => new(404, "feature_flag.not_found", $"Feature flag '{id}' was not found.");
}
