using Microsoft.EntityFrameworkCore;
using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Identity.Infrastructure.Models;

namespace AllTech.Identity.Implementation.Services;

public class AuditService(IdentityDbContext db) : IAuditService
{
    public async Task WriteAsync(
        string action,
        Actor? actor,
        Guid? targetId,
        string? targetType,
        string? detail,
        string? ipAddress = null,
        CancellationToken ct = default)
    {
        db.AuditLogs.Add(new AuditLogEntry
        {
            Action = action,
            ActorId = actor?.UserId,
            ActorType = "user",
            ResourceId = targetId,
            ResourceType = targetType,
            NewValues = detail,
            IpAddress = ipAddress
        });

        await db.SaveChangesAsync(ct);
    }

    public async Task<PagedResult<AuditLogDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? actorType,
        string? resourceType,
        CancellationToken ct = default)
    {
        var query = db.AuditLogs.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
            query = query.Where(a => a.Action.Contains(search) ||
                                     (a.ResourceType != null && a.ResourceType.Contains(search)));
        if (!string.IsNullOrWhiteSpace(actorType))
            query = query.Where(a => a.ActorType == actorType);
        if (!string.IsNullOrWhiteSpace(resourceType))
            query = query.Where(a => a.ResourceType == resourceType);

        var total = await query.CountAsync(ct);

        // Left-join to Users to resolve actor name
        var items = await (
            from a in query.OrderByDescending(a => a.CreatedAtUtc).Skip((page - 1) * pageSize).Take(pageSize)
            join u in db.Users on a.ActorId equals u.Id into uj
            from u in uj.DefaultIfEmpty()
            select new AuditLogDto(
                a.Id,
                a.ActorId,
                u != null ? u.FullName : null,
                a.ActorType,
                a.Action,
                a.ResourceType,
                a.ResourceId,
                a.OldValues,
                a.NewValues,
                a.IpAddress,
                a.UserAgent,
                a.CorrelationId,
                a.MerchantId,
                a.CreatedAtUtc)
        ).ToListAsync(ct);

        return new PagedResult<AuditLogDto>(page, pageSize, total,
            (int)Math.Ceiling(total / (double)pageSize), items);
    }
}
