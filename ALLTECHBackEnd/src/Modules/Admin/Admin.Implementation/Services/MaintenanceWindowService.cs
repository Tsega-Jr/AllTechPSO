using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class MaintenanceWindowService(AdminDbContext db) : IMaintenanceWindowService
{
    public async Task<IReadOnlyList<MaintenanceWindowDto>> ListAsync(bool? activeOnly, CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var q = db.MaintenanceWindows.AsNoTracking();
        if (activeOnly == true)
            q = q.Where(w => w.StartsAtUtc <= now && w.EndsAtUtc >= now);
        return await q
            .OrderByDescending(w => w.StartsAtUtc)
            .Select(w => ToDto(w))
            .ToListAsync(ct);
    }

    public async Task<MaintenanceWindowDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var w = await db.MaintenanceWindows.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw NotFound(id);
        return ToDto(w);
    }

    public async Task<MaintenanceWindowDto> CreateAsync(Guid actorId, CreateMaintenanceWindowRequest request, CancellationToken ct = default)
    {
        if (request.EndsAtUtc <= request.StartsAtUtc)
            throw new DomainException(400, "maintenance_window.invalid_range", "EndsAtUtc must be after StartsAtUtc.");

        var w = new MaintenanceWindow
        {
            StartsAtUtc = request.StartsAtUtc,
            EndsAtUtc   = request.EndsAtUtc,
            Scope       = request.Scope.Trim(),
            Message     = request.Message.Trim(),
            CreatedBy   = actorId
        };
        db.MaintenanceWindows.Add(w);
        await db.SaveChangesAsync(ct);
        return ToDto(w);
    }

    public async Task<MaintenanceWindowDto> UpdateAsync(Guid id, Guid actorId, UpdateMaintenanceWindowRequest request, CancellationToken ct = default)
    {
        if (request.EndsAtUtc <= request.StartsAtUtc)
            throw new DomainException(400, "maintenance_window.invalid_range", "EndsAtUtc must be after StartsAtUtc.");

        var w = await db.MaintenanceWindows.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw NotFound(id);

        w.StartsAtUtc = request.StartsAtUtc;
        w.EndsAtUtc   = request.EndsAtUtc;
        w.Scope       = request.Scope.Trim();
        w.Message     = request.Message.Trim();
        w.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(w);
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var w = await db.MaintenanceWindows.FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw NotFound(id);
        db.MaintenanceWindows.Remove(w);
        await db.SaveChangesAsync(ct);
    }

    public async Task<MaintenanceWindowDto?> GetActiveAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var w = await db.MaintenanceWindows.AsNoTracking()
            .Where(x => x.StartsAtUtc <= now && x.EndsAtUtc >= now)
            .OrderBy(x => x.StartsAtUtc)
            .FirstOrDefaultAsync(ct);
        return w is null ? null : ToDto(w);
    }

    private static MaintenanceWindowDto ToDto(MaintenanceWindow w)
    {
        var now = DateTime.UtcNow;
        return new(w.Id, w.StartsAtUtc, w.EndsAtUtc, w.Scope, w.Message,
            w.CreatedBy, w.CreatedAtUtc, w.StartsAtUtc <= now && w.EndsAtUtc >= now);
    }

    private static DomainException NotFound(Guid id)
        => new(404, "maintenance_window.not_found", $"Maintenance window '{id}' was not found.");
}
