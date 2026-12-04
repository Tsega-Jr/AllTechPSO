using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class OperationalAlertService(AdminDbContext db) : IOperationalAlertService
{
    public async Task<IReadOnlyList<OperationalAlertDto>> ListAsync(string? status, string? severity, CancellationToken ct = default)
    {
        var query = db.OperationalAlerts.AsNoTracking();
        if (status is not null) query = query.Where(a => a.Status == status);
        if (severity is not null) query = query.Where(a => a.Severity == severity);

        return await query
            .OrderByDescending(a => a.CreatedAtUtc)
            .Select(a => ToDto(a))
            .ToListAsync(ct);
    }

    public async Task<OperationalAlertDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var alert = await db.OperationalAlerts.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw NotFound(id);
        return ToDto(alert);
    }

    public async Task<OperationalAlertDto> CreateAsync(Guid actorId, CreateAlertRequest request, CancellationToken ct = default)
    {
        var alert = new OperationalAlert
        {
            AlertType = request.AlertType.Trim(),
            Severity = request.Severity.Trim(),
            Source = request.Source?.Trim(),
            Message = request.Message.Trim(),
            Payload = request.Payload,
            Status = "open"
        };
        db.OperationalAlerts.Add(alert);
        await db.SaveChangesAsync(ct);
        return ToDto(alert);
    }

    public async Task<OperationalAlertDto> AcknowledgeAsync(Guid actorId, Guid id, AcknowledgeAlertRequest request, CancellationToken ct = default)
    {
        var alert = await db.OperationalAlerts.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw NotFound(id);

        if (alert.Status != "open")
            throw new DomainException(400, "operational_alert.invalid_state", $"Cannot acknowledge an alert in '{alert.Status}' state.");

        alert.Status = "acknowledged";
        alert.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(alert);
    }

    public async Task<OperationalAlertDto> ResolveAsync(Guid actorId, Guid id, ResolveAlertRequest request, CancellationToken ct = default)
    {
        var alert = await db.OperationalAlerts.FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw NotFound(id);

        if (alert.Status == "resolved")
            throw new DomainException(400, "operational_alert.already_resolved", "Alert is already resolved.");

        alert.Status = "resolved";
        alert.ResolvedAtUtc = DateTime.UtcNow;
        alert.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(alert);
    }

    private static OperationalAlertDto ToDto(OperationalAlert a)
        => new(a.Id, a.AlertType, a.Severity, a.Source, a.Message, a.Payload, a.Status, a.CreatedAtUtc, a.ResolvedAtUtc);

    private static DomainException NotFound(Guid id)
        => new(404, "operational_alert.not_found", $"Alert '{id}' was not found.");
}
