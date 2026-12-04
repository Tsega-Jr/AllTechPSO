using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Approvals.Services;

/// <summary>Execution history and failed operations for approved requests.</summary>
public interface IApprovalOperationsService
{
    Task<PagedExecutions> ListExecutionsAsync(string? executionState, string? module, int page, int pageSize, CancellationToken ct);
    Task<IReadOnlyList<FailedOperationDto>> ListFailedAsync(CancellationToken ct);
    Task<FailedOperationPayloadDto> GetPayloadAsync(Guid id, CancellationToken ct);
    Task<ApprovalDto> RetryAsync(Guid id, Actor actor, CancellationToken ct);
}

public class ApprovalOperationsService(
    AdminDbContext db,
    IApprovalService approvals,
    IEnumerable<IApprovalEffectApplier> appliers) : IApprovalOperationsService
{
    private readonly IApprovalEffectApplier[] _appliers = appliers.ToArray();

    private bool IsLocal(string actionType) =>
        !ApprovalRouting.IsFrozen(actionType) && _appliers.Any(a => a.Handles(actionType));

    public async Task<PagedExecutions> ListExecutionsAsync(string? executionState, string? module, int page, int pageSize, CancellationToken ct)
    {
        page = Math.Max(1, page);
        var q = db.ApprovalRequests.AsNoTracking().Where(a => a.Status == "approved");

        if (!string.IsNullOrWhiteSpace(executionState))
            q = q.Where(a => a.ExecutionState == executionState);
        if (!string.IsNullOrWhiteSpace(module))
            q = q.Where(a => a.TargetModule == module);

        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderByDescending(a => a.UpdatedAtUtc ?? a.RequestedAtUtc)
            .ThenByDescending(a => a.RequestedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(a => new
            {
                a.Id, a.ActionType, a.TargetModule, a.TargetEntityId, a.ExecutionState,
                a.LastError, a.OwnerVersion,
                DecidedAt = a.Decisions.Where(d => d.Decision == "approved").Max(d => (DateTime?)d.DecidedAtUtc)
            })
            .ToListAsync(ct);

        var ids = rows.Select(r => r.Id).ToList();
        var outbox = await db.AdminOutbox.AsNoTracking()
            .Where(o => ids.Contains(o.ApprovalId))
            .ToDictionaryAsync(o => o.ApprovalId, ct);

        var items = rows.Select(r =>
        {
            outbox.TryGetValue(r.Id, out var o);
            var local = IsLocal(r.ActionType);
            return new ExecutionDto(
                r.Id, r.ActionType, r.TargetModule,
                ApprovalRouting.Mode(r.ActionType, local),
                o?.Endpoint ?? ApprovalRouting.Endpoint(r.ActionType, r.TargetModule, r.TargetEntityId, local),
                r.ExecutionState,
                o?.Status,
                o?.Attempts ?? (r.ExecutionState == "not_started" ? 0 : 1),
                o?.ProcessedAtUtc ?? o?.UpdatedAtUtc ?? r.DecidedAt,
                o is { Status: "pending" } ? o.NextAttemptAtUtc : null,
                o?.LastError ?? r.LastError,
                r.OwnerVersion,
                r.DecidedAt);
        }).ToList();

        return new PagedExecutions(items, total, page, pageSize, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<IReadOnlyList<FailedOperationDto>> ListFailedAsync(CancellationToken ct)
    {
        var outboxRows = await db.AdminOutbox.AsNoTracking()
            .Where(o => o.Status == "dead" || o.Status == "failed" || (o.Status == "pending" && o.Attempts > 0 && o.LastError != null))
            .ToListAsync(ct);

        var approvalIds = outboxRows.Select(o => o.ApprovalId).ToList();
        var related = await db.ApprovalRequests.AsNoTracking()
            .Where(a => approvalIds.Contains(a.Id))
            .ToDictionaryAsync(a => a.Id, ct);

        var result = new List<FailedOperationDto>();
        foreach (var o in outboxRows)
        {
            related.TryGetValue(o.ApprovalId, out var a);
            var state = a?.ExecutionState;
            var status = o.Status == "pending" ? "retrying"
                       : state == "rejected_by_owner" ? "rejected_by_owner"
                       : "failed";
            result.Add(new FailedOperationDto(
                o.Id, o.ApprovalId, a?.ActionType ?? "unknown", o.TargetModule, o.Endpoint,
                o.LastError ?? a?.LastError ?? "No error recorded.",
                o.Attempts, o.UpdatedAtUtc ?? o.CreatedAtUtc,
                o.Status == "pending" ? o.NextAttemptAtUtc : null,
                status, "outbox", CanRetry: state == "failed"));
        }

        // Failures with no outbox row: synchronous owner calls (KYB) and Admin-local appliers.
        var withOutbox = outboxRows.Select(o => o.ApprovalId).ToHashSet();
        var direct = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.Status == "approved" && (a.ExecutionState == "failed" || a.ExecutionState == "rejected_by_owner"))
            .ToListAsync(ct);

        foreach (var a in direct.Where(a => !withOutbox.Contains(a.Id)))
        {
            var local = IsLocal(a.ActionType);
            result.Add(new FailedOperationDto(
                a.Id, a.Id, a.ActionType, a.TargetModule,
                ApprovalRouting.Endpoint(a.ActionType, a.TargetModule, a.TargetEntityId, local),
                a.LastError ?? "No error recorded.",
                1, a.UpdatedAtUtc ?? a.RequestedAtUtc, null,
                a.ExecutionState == "rejected_by_owner" ? "rejected_by_owner" : "failed",
                "approval",
                // KYB retries would re-enter the outbox, which KYB never used; keep those manual.
                CanRetry: a.ExecutionState == "failed" && !ApprovalRouting.IsMerchantKybApprove(a.ActionType)));
        }

        return result.OrderByDescending(r => r.LastAttemptAtUtc).ToList();
    }

    public async Task<FailedOperationPayloadDto> GetPayloadAsync(Guid id, CancellationToken ct)
    {
        var o = await db.AdminOutbox.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id || x.ApprovalId == id, ct);
        if (o is not null)
            return new FailedOperationPayloadDto(o.Id, o.ApprovalId, o.Endpoint, o.IdempotencyKey, o.PayloadJson);

        var a = await db.ApprovalRequests.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct)
            ?? throw new DomainException(404, "operation.not_found", "Operation not found.");
        var local = IsLocal(a.ActionType);
        return new FailedOperationPayloadDto(a.Id, a.Id,
            ApprovalRouting.Endpoint(a.ActionType, a.TargetModule, a.TargetEntityId, local), a.Id.ToString(), a.ProposalJson);
    }

    public async Task<ApprovalDto> RetryAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var approvalId = await db.AdminOutbox.AsNoTracking()
            .Where(o => o.Id == id).Select(o => (Guid?)o.ApprovalId).FirstOrDefaultAsync(ct) ?? id;

        var actionType = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.Id == approvalId).Select(a => a.ActionType).FirstOrDefaultAsync(ct);
        if (actionType is not null && ApprovalRouting.IsMerchantKybApprove(actionType))
            throw new DomainException(409, "operation.retry_unsupported",
                "Merchant approvals are executed synchronously. Re-run the approval from the merchant's KYB review.");

        return await approvals.RetryExecutionAsync(approvalId, actor, ct);
    }
}
