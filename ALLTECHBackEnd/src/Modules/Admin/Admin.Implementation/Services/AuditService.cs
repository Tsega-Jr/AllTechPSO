using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class AuditService(AdminDbContext db) : IAuditService
{
    public async Task<PagedAuditLogs> ListAsync(AuditLogFilter filter, CancellationToken ct = default)
    {
        var q = db.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(filter.Search))
            q = q.Where(a => a.Action.Contains(filter.Search) ||
                             (a.ActorName != null && a.ActorName.Contains(filter.Search)) ||
                             (a.EntityId != null && a.EntityId.Contains(filter.Search)));

        if (!string.IsNullOrWhiteSpace(filter.Module))
            q = q.Where(a => a.SourceModule == filter.Module);

        if (!string.IsNullOrWhiteSpace(filter.Action))
            q = q.Where(a => a.Action.StartsWith(filter.Action));

        if (!string.IsNullOrWhiteSpace(filter.ActorId) && Guid.TryParse(filter.ActorId, out var actorGuid))
            q = q.Where(a => a.ActorId == actorGuid);

        if (!string.IsNullOrWhiteSpace(filter.EntityType))
            q = q.Where(a => a.EntityType == filter.EntityType);

        if (!string.IsNullOrWhiteSpace(filter.EntityId))
            q = q.Where(a => a.EntityId == filter.EntityId);

        if (!string.IsNullOrWhiteSpace(filter.MerchantId) && Guid.TryParse(filter.MerchantId, out var mGuid))
            q = q.Where(a => a.MerchantId == mGuid);

        if (!string.IsNullOrWhiteSpace(filter.Outcome))
            q = q.Where(a => a.Outcome == filter.Outcome);

        if (!string.IsNullOrWhiteSpace(filter.CorrelationId))
            q = q.Where(a => a.CorrelationId == filter.CorrelationId);

        if (filter.From.HasValue)
            q = q.Where(a => a.OccurredAtUtc >= filter.From.Value);

        if (filter.To.HasValue)
            q = q.Where(a => a.OccurredAtUtc <= filter.To.Value);

        var total = await q.CountAsync(ct);
        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 200);

        var items = await q
            .OrderByDescending(a => a.OccurredAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => ToDto(a))
            .ToListAsync(ct);

        return new PagedAuditLogs(items, total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<AuditLogDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var log = await db.AuditLogs.AsNoTracking()
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new DomainException(404, "audit.not_found", $"Audit log '{id}' was not found.");
        return ToDto(log);
    }

    public async Task IngestBatchAsync(IReadOnlyList<IngestAuditEventRequest> events, CancellationToken ct = default)
    {
        if (events.Count == 0) return;

        var incomingIds = events.Select(e => e.EventId).ToList();
        var existing = await db.AuditLogs
            .Where(a => incomingIds.Contains(a.EventId))
            .Select(a => a.EventId)
            .ToHashSetAsync(ct);

        foreach (var ev in events.Where(e => !existing.Contains(e.EventId)))
        {
            var log = new AuditLog
            {
                EventId          = ev.EventId,
                OccurredAtUtc    = ev.OccurredAtUtc,
                SourceModule     = ev.SourceModule,
                ActorType        = ev.ActorType,
                ActorId          = ev.ActorId,
                ActorName        = ev.ActorName,
                ActorRoleSnapshot = ev.ActorRoleSnapshot,
                Action           = ev.Action,
                EntityType       = ev.EntityType,
                EntityId         = ev.EntityId,
                MerchantId       = ev.MerchantId,
                Outcome          = ev.Outcome,
                ReasonText       = ev.ReasonText,
                Before           = ev.Before,
                After            = ev.After,
                IpAddress        = ev.IpAddress,
                UserAgent        = ev.UserAgent,
                CorrelationId    = ev.CorrelationId,
                ApprovalId       = ev.ApprovalId,
                Hash             = ComputeHash(ev)
            };
            db.AuditLogs.Add(log);
        }

        await db.SaveChangesAsync(ct);
    }

    private static string ComputeHash(IngestAuditEventRequest ev) =>
        AuditHash.Compute(ev.EventId, ev.OccurredAtUtc, ev.SourceModule, ev.ActorId, ev.Action, ev.EntityId, ev.Outcome);

    private static AuditLogDto ToDto(AuditLog a) => new(
        a.Id, a.EventId, a.OccurredAtUtc, a.SourceModule,
        a.ActorType, a.ActorId, a.ActorName, a.ActorRoleSnapshot,
        a.Action, a.EntityType, a.EntityId, a.MerchantId,
        a.Outcome, a.ReasonText, a.Before, a.After,
        a.IpAddress, a.CorrelationId, a.ApprovalId
    );
}
