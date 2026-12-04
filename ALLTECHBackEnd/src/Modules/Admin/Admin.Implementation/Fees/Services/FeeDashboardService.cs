using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Implementation.Fees.Services;

// ── DTOs ────────────────────────────────────────────────────────────────────

public record FeeUpcomingItemDto(
    /// <summary>fee_version | provider_schedule</summary>
    string Kind,
    Guid Id,
    Guid? FeePlanId,
    string Label,
    DateTime? EffectiveFromUtc,
    Guid? ApprovalRequestId
);

public record FeePendingApprovalDto(
    Guid ApprovalId,
    string ActionType,
    string TargetEntityType,
    Guid? TargetEntityId,
    string Reason,
    Guid RequestedBy,
    DateTime RequestedAtUtc,
    DateTime ExpiresAtUtc
);

public record FeeExpiringOverrideDto(
    Guid Id,
    Guid MerchantId,
    string? MerchantName,
    string RuleName,
    DateTime? ExpiresAtUtc
);

public record FeeDashboardDto(
    int TotalPlans,
    int ActivePlans,
    IReadOnlyDictionary<string, int> PlansByStatus,
    int DraftVersions,
    int PendingVersions,
    int ScheduledVersions,
    int PendingFeeApprovals,
    int ActiveOverrides,
    int ActiveProviderSchedules,
    IReadOnlyList<FeeUpcomingItemDto> Upcoming,
    IReadOnlyList<FeePendingApprovalDto> PendingApprovals,
    IReadOnlyList<FeeExpiringOverrideDto> ExpiringOverrides,
    IReadOnlyList<AuditLogDto> RecentChanges
);

public record FeeAuditFilter(
    string? Search = null,
    string? EntityType = null,
    IReadOnlyCollection<string>? EntityIds = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 50
);

// ── Service ─────────────────────────────────────────────────────────────────

public interface IFeeDashboardService
{
    Task<FeeDashboardDto> GetAsync(CancellationToken ct);
    Task<PagedAuditLogs> AuditAsync(FeeAuditFilter filter, CancellationToken ct);
}

/// <summary>
/// Configuration metrics for the fee module. Fee revenue and provider costs are not
/// computed here; those belong to Payment's reporting APIs.
/// </summary>
public class FeeDashboardService(AdminDbContext db) : IFeeDashboardService
{
    public async Task<FeeDashboardDto> GetAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var planStatuses = await db.FeePlans.AsNoTracking()
            .GroupBy(p => p.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var versionStatuses = await db.FeePlanVersions.AsNoTracking()
            .GroupBy(v => v.Status).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var feeApprovals = FeeApprovals();
        var pending = await feeApprovals.Where(a => a.Status == "pending")
            .OrderBy(a => a.ExpiresAtUtc)
            .Select(a => new FeePendingApprovalDto(a.Id, a.ActionType, a.TargetEntityType, a.TargetEntityId,
                a.Reason, a.RequestedBy, a.RequestedAtUtc, a.ExpiresAtUtc))
            .ToListAsync(ct);

        var upcomingVersions = await db.FeePlanVersions.AsNoTracking().Include(v => v.FeePlan)
            .Where(v => v.Status == FeeStatuses.Scheduled)
            .OrderBy(v => v.EffectiveFromUtc).Take(10)
            .Select(v => new FeeUpcomingItemDto("fee_version", v.Id, v.FeePlanId,
                v.FeePlan.Name + " · V" + v.VersionNumber, v.EffectiveFromUtc, v.ApprovalRequestId))
            .ToListAsync(ct);

        var upcomingSchedules = await db.ProviderFeeSchedules.AsNoTracking()
            .Where(s => s.Status == FeeStatuses.Scheduled)
            .OrderBy(s => s.EffectiveFromUtc).Take(10)
            .Select(s => new FeeUpcomingItemDto("provider_schedule", s.Id, null,
                s.ProviderCode + " · v" + s.VersionNumber, s.EffectiveFromUtc, s.ApprovalRequestId))
            .ToListAsync(ct);

        var horizon = now.AddDays(30);
        var expiring = await db.MerchantFeeOverrides.AsNoTracking().Include(o => o.FeeRule)
            .Where(o => o.Status == FeeStatuses.Active && o.ExpiresAtUtc != null && o.ExpiresAtUtc <= horizon)
            .OrderBy(o => o.ExpiresAtUtc).Take(10)
            .Select(o => new FeeExpiringOverrideDto(o.Id, o.MerchantId, o.MerchantNameSnapshot, o.FeeRule.Name, o.ExpiresAtUtc))
            .ToListAsync(ct);

        var activeOverrides = await db.MerchantFeeOverrides.CountAsync(o => o.Status == FeeStatuses.Active, ct);
        var activeSchedules = await db.ProviderFeeSchedules.CountAsync(s => s.Status == FeeStatuses.Active, ct);

        var recent = await AuditAsync(new FeeAuditFilter(PageSize: 10), ct);

        return new FeeDashboardDto(
            planStatuses.Values.Sum(),
            planStatuses.GetValueOrDefault(FeeStatuses.Active),
            planStatuses,
            versionStatuses.GetValueOrDefault(FeeStatuses.Draft),
            versionStatuses.GetValueOrDefault(FeeStatuses.PendingApproval),
            versionStatuses.GetValueOrDefault(FeeStatuses.Scheduled),
            pending.Count,
            activeOverrides,
            activeSchedules,
            upcomingVersions.Concat(upcomingSchedules).OrderBy(u => u.EffectiveFromUtc).Take(10).ToList(),
            pending.Take(10).ToList(),
            expiring,
            recent.Items);
    }

    public async Task<PagedAuditLogs> AuditAsync(FeeAuditFilter filter, CancellationToken ct)
    {
        // Fee lifecycle events, plus approval decisions on fee requests.
        var feeApprovalIds = FeeApprovals().Select(a => a.Id);
        var q = db.AuditLogs.AsNoTracking().Where(a =>
            a.Action.StartsWith("fee.") ||
            a.Action.StartsWith("provider_fee.") ||
            (a.ApprovalId != null && a.Action.StartsWith("approval.") && feeApprovalIds.Contains(a.ApprovalId.Value)));

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            q = q.Where(a => a.Action.ToLower().Contains(s)
                          || (a.ActorName != null && a.ActorName.ToLower().Contains(s))
                          || (a.ReasonText != null && a.ReasonText.ToLower().Contains(s))
                          || (a.EntityId != null && a.EntityId.Contains(s)));
        }
        if (!string.IsNullOrWhiteSpace(filter.EntityType))
            q = q.Where(a => a.EntityType == filter.EntityType);
        if (filter.EntityIds is { Count: > 0 } ids)
        {
            var list = ids.ToList();
            q = q.Where(a => a.EntityId != null && list.Contains(a.EntityId));
        }
        if (filter.From is { } from) q = q.Where(a => a.OccurredAtUtc >= from);
        if (filter.To is { } to) q = q.Where(a => a.OccurredAtUtc <= to);

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 200);
        var total = await q.CountAsync(ct);
        var rows = await q.OrderByDescending(a => a.OccurredAtUtc)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(ct);

        return new PagedAuditLogs(rows.Select(ToDto).ToList(), total, page, pageSize,
            (int)Math.Ceiling(total / (double)pageSize));
    }

    private IQueryable<ApprovalRequest> FeeApprovals() =>
        db.ApprovalRequests.AsNoTracking()
            .Where(a => a.ActionType.StartsWith("fee.") || a.ActionType.StartsWith("provider_fee."));

    private static AuditLogDto ToDto(AuditLog a) => new(
        a.Id, a.EventId, a.OccurredAtUtc, a.SourceModule, a.ActorType, a.ActorId, a.ActorName,
        a.ActorRoleSnapshot, a.Action, a.EntityType, a.EntityId, a.MerchantId, a.Outcome, a.ReasonText,
        a.Before, a.After, a.IpAddress, a.CorrelationId, a.ApprovalId);
}
