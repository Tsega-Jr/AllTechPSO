using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.Risk;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Approvals.Services;

public class ApprovalService(
    AdminDbContext db,
    IMerchantApiClient merchantApi,
    IEnumerable<IApprovalEffectApplier> appliers,
    IAdminAuditWriter audit,
    RiskRuleOptions? riskRules = null) : IApprovalService
{
    private const string DefaultKybApproveReason = "Compliance and KYB verification approved.";

    private static readonly HashSet<string> MoneyActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "refund.approve", "settlement.approve", "settlement.payment_confirm",
        "ledger.adjustment.post", "merchant.settings.increase_limit",
        "merchant.settlement_account.change", "payout.retry"
    };

    private static readonly HashSet<string> Priorities = new(StringComparer.OrdinalIgnoreCase)
    {
        "low", "medium", "high", "critical"
    };

    private readonly IApprovalEffectApplier[] _appliers = appliers.ToArray();

    // ── Create ───────────────────────────────────────────────────────────────

    public async Task<ApprovalDto> CreateAsync(CreateApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        var entity = await StageAsync(request, actor, caller, ipAddress, ct);
        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<ApprovalRequest> StageAsync(CreateApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.ActionType))
            throw new DomainException(400, "approval.action_required", "An action type is required.");

        // Risk rules live in Payment. Until Payment exposes its risk-rule commands, an approved
        // change would be refused (404) and could not be retried, so it is not accepted at all.
        if (RiskRuleProposalValidator.IsRiskRuleAction(request.ActionType) && riskRules?.PaymentCommandsEnabled != true)
            throw new DomainException(409, "risk.owner_not_ready",
                "Payment has not released its risk rule commands yet, so risk rule changes cannot be requested.");

        PaymentProposalValidator.Validate(request.ActionType, request.TargetEntityId, request.ProposalJson);

        // One open request per payment record and action: a second click must not queue a second
        // refund, and must not send a second command while the first is still being delivered.
        if (string.Equals(request.TargetModule, "payment", StringComparison.OrdinalIgnoreCase) &&
            request.TargetEntityId is { } targetId && targetId != Guid.Empty &&
            await db.ApprovalRequests.AnyAsync(a => a.ActionType == request.ActionType && a.TargetEntityId == targetId &&
                                                     (a.Status == "pending" ||
                                                      (a.Status == "approved" && a.ExecutionState == "applying")), ct))
            throw new DomainException(409, "approval.duplicate_pending",
                "This action on this record is already waiting for a decision or being sent to Payment.");

        var policy = ApprovalRouting.IsFrozen(request.ActionType)
            ? null
            : await db.ApprovalPolicies.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ActionType == request.ActionType && p.IsActive, ct);

        if (policy is not null && !caller.Has(policy.ProposerPermission))
            throw new DomainException(403, "approval.proposer_forbidden",
                $"You need the '{policy.ProposerPermission}' permission to request '{request.ActionType}'.");

        var now = DateTime.UtcNow;
        var expiryHours = policy?.ExpiryHours ?? (MoneyActions.Contains(request.ActionType) ? 24 : 72);
        // Maker-checker: at least one approver, even if an old policy row still says 0.
        var required = Math.Max(1, policy?.RequiredApprovals ?? 1);
        // Above the threshold a second approver is needed (2+ unchanged).
        if (policy?.AmountThresholdMinor is { } threshold && request.AmountMinor is { } amount && amount > threshold)
            required = Math.Max(required, 2);

        var risk = string.IsNullOrWhiteSpace(request.RiskLevel) ? "low" : request.RiskLevel.ToLowerInvariant();

        var entity = new ApprovalRequest
        {
            ActionType        = request.ActionType,
            TargetModule      = request.TargetModule,
            TargetEntityType  = request.TargetEntityType,
            TargetEntityId    = request.TargetEntityId,
            ProposalJson      = string.IsNullOrWhiteSpace(request.ProposalJson) ? "{}" : request.ProposalJson,
            CurrentJson       = string.IsNullOrWhiteSpace(request.CurrentJson) ? "{}" : request.CurrentJson,
            Reason            = request.Reason,
            RiskLevel         = risk,
            Priority          = Priorities.Contains(risk) ? risk : "medium",
            AmountMinor       = request.AmountMinor,
            Currency          = request.Currency,
            RequestedBy       = actor.UserId,
            RequestedByRoles  = caller.Roles.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            RequestedAtUtc    = now,
            Status            = "pending",
            ExpiresAtUtc      = now.AddHours(expiryHours),
            RequiredApprovals = required,
            ExecutionState    = "not_started",
            RowVersion        = 0,
            PolicySnapshot    = policy is null ? null : JsonSerializer.Serialize(ToSnapshot(policy))
        };

        db.ApprovalRequests.Add(entity);
        audit.Record("approval.request.create", actor.UserId, actor.Email, "ApprovalRequest", entity.Id.ToString(),
            request.Reason, after: new { entity.ActionType, entity.TargetEntityType, entity.TargetEntityId, entity.RequiredApprovals },
            approvalId: entity.Id, ipAddress: ipAddress);

        return entity;
    }

    // ── Queries ──────────────────────────────────────────────────────────────

    public async Task<PagedApprovals> ListAsync(ApprovalFilter filter, Guid currentUserId, CancellationToken ct)
    {
        var q = db.ApprovalRequests.Include(a => a.Decisions).AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Status))
            q = q.Where(a => a.Status == filter.Status);

        if (!string.IsNullOrWhiteSpace(filter.ActionType))
            q = q.Where(a => a.ActionType == filter.ActionType);

        if (!string.IsNullOrWhiteSpace(filter.ActionTypePrefix))
            q = q.Where(a => a.ActionType.StartsWith(filter.ActionTypePrefix));

        if (!string.IsNullOrWhiteSpace(filter.Module))
            q = q.Where(a => a.TargetModule == filter.Module);

        if (!string.IsNullOrWhiteSpace(filter.RiskLevel))
            q = q.Where(a => a.RiskLevel == filter.RiskLevel);

        if (!string.IsNullOrWhiteSpace(filter.Priority))
            q = q.Where(a => a.Priority == filter.Priority);

        if (!string.IsNullOrWhiteSpace(filter.ExecutionState))
            q = q.Where(a => a.ExecutionState == filter.ExecutionState);

        if (filter.RequestedBy.HasValue)
            q = q.Where(a => a.RequestedBy == filter.RequestedBy.Value);

        if (filter.MineOnly)
            q = q.Where(a => a.RequestedBy == currentUserId);

        if (filter.TargetEntityIds is { Count: > 0 } targetIds)
            q = q.Where(a => a.TargetEntityId != null && targetIds.Contains(a.TargetEntityId.Value));

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var s = filter.Search.Trim().ToLower();
            q = q.Where(a => a.ActionType.ToLower().Contains(s)
                          || a.Reason.ToLower().Contains(s)
                          || a.TargetEntityType.ToLower().Contains(s));
        }

        var page = Math.Max(1, filter.Page);
        var total = await q.CountAsync(ct);
        var items = await q
            .OrderByDescending(a => a.RequestedAtUtc)
            .Skip((page - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .ToListAsync(ct);

        return new PagedApprovals(
            items.Select(ToDto).ToList(),
            total,
            page,
            filter.PageSize,
            (int)Math.Ceiling(total / (double)filter.PageSize)
        );
    }

    public Task<ApprovalSummaryDto> SummaryAsync(Guid currentUserId, CancellationToken ct)
        => SummaryAsync(currentUserId, CallerContext.Empty, ct);

    public async Task<ApprovalSummaryDto> SummaryAsync(Guid currentUserId, CallerContext caller, CancellationToken ct)
    {
        var rows = await db.ApprovalRequests.AsNoTracking()
            .GroupBy(a => new { a.Status, a.ExecutionState })
            .Select(g => new { g.Key.Status, g.Key.ExecutionState, Count = g.Count() })
            .ToListAsync(ct);

        int Count(Func<string, string, bool> match) => rows.Where(r => match(r.Status, r.ExecutionState)).Sum(r => r.Count);

        var mine = await db.ApprovalRequests.CountAsync(a => a.RequestedBy == currentUserId && a.Status == "pending", ct);

        return new ApprovalSummaryDto(
            Pending:          Count((s, _) => s == "pending"),
            Approved:         Count((s, _) => s == "approved"),
            Rejected:         Count((s, _) => s == "rejected"),
            ChangesRequested: Count((s, _) => s == "changes_requested"),
            Cancelled:        Count((s, _) => s == "cancelled"),
            Expired:          Count((s, _) => s == "expired"),
            ExecutionFailed:  Count((s, e) => s == "approved" && (e == "failed" || e == "rejected_by_owner")),
            Completed:        Count((s, e) => s == "approved" && e == "applied"),
            MyOpenRequests:   mine,
            AwaitingMe:       await CountAwaitingAsync(currentUserId, caller, ct));
    }

    /// <summary>
    /// Pending requests this caller could approve right now, using the same rules as
    /// <see cref="ApproveAsync"/> and <see cref="EnforceDeciderAsync"/>: not their own, not
    /// expired, not already approved by them, approver permission held, no same-role conflict.
    /// </summary>
    private async Task<int> CountAwaitingAsync(Guid currentUserId, CallerContext caller, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var pending = await db.ApprovalRequests.AsNoTracking()
            .Where(a => a.Status == "pending" && a.RequestedBy != currentUserId && a.ExpiresAtUtc > now
                     && !a.Decisions.Any(d => d.DecidedBy == currentUserId && d.Decision == "approved"))
            .Select(a => new { a.ActionType, a.PolicySnapshot, a.RequestedByRoles })
            .ToListAsync(ct);
        if (pending.Count == 0) return 0;

        var live = await db.ApprovalPolicies.AsNoTracking().Where(p => p.IsActive).ToListAsync(ct);
        var livePolicies = live
            .GroupBy(p => p.ActionType)
            .ToDictionary(g => g.Key, g => ToSnapshot(g.First()));

        return pending.Count(a =>
        {
            if (ApprovalRouting.IsFrozen(a.ActionType)) return true;
            var policy = ReadSnapshot(a.PolicySnapshot) ?? livePolicies.GetValueOrDefault(a.ActionType);
            if (policy is null) return true;
            if (!caller.Has(policy.ApproverPermission)) return false;
            return !(policy.ForbiddenSameRole &&
                     a.RequestedByRoles.Any(r => caller.Roles.Contains(r, StringComparer.OrdinalIgnoreCase)));
        });
    }

    public async Task<ApprovalDto> GetAsync(Guid id, CancellationToken ct) => ToDto(await LoadAsync(id, ct));

    // ── Decisions ────────────────────────────────────────────────────────────

    public async Task<ApprovalDto> ApproveAsync(
        Guid id,
        DecideApprovalRequest request,
        Actor actor,
        CallerContext caller,
        string? ipAddress,
        string? authorizationHeader,
        string? correlationId,
        CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);

        if (entity.Status != "pending")
            throw new DomainException(409, "state.invalid_transition", $"Cannot approve a request in '{entity.Status}' status.");

        await ThrowIfExpiredAsync(entity, ct);

        if (entity.RequestedBy == actor.UserId)
            throw new DomainException(403, "approval.self_approval_forbidden", "You cannot approve your own request.");

        if (entity.RowVersion != request.RowVersion)
            throw new DomainException(409, "approval.conflict", "The request was modified. Reload and try again.");

        if (entity.Decisions.Any(d => d.DecidedBy == actor.UserId && d.Decision == "approved"))
            throw new DomainException(409, "approval.already_decided", "You have already approved this request.");

        await EnforceDeciderAsync(entity, caller, ct);

        var approvedCount = entity.Decisions.Count(d => d.Decision == "approved") + 1;
        var isFinal = approvedCount >= entity.RequiredApprovals;
        var applier = FindApplier(entity.ActionType);

        db.ApprovalDecisions.Add(new ApprovalDecision
        {
            ApprovalId   = entity.Id,
            DecidedBy    = actor.UserId,
            Decision     = "approved",
            Reason       = request.Reason,
            DecidedAtUtc = DateTime.UtcNow,
            IpAddress    = ipAddress
        });

        if (isFinal)
        {
            entity.Status         = "approved";
            entity.ExecutionState = "applying";
            entity.RowVersion++;

            // Owner-dispatched actions go through the outbox. KYB calls Merchant synchronously
            // and Admin-local actions are applied below, so neither gets an outbox row.
            if (!ApprovalRouting.IsMerchantKybApprove(entity.ActionType) && applier is null)
            {
                db.AdminOutbox.Add(new AdminOutbox
                {
                    ApprovalId       = entity.Id,
                    TargetModule     = entity.TargetModule,
                    Endpoint         = ApprovalRouting.BuildEndpoint(entity.ActionType, entity.TargetModule, entity.TargetEntityId),
                    PayloadJson      = entity.ProposalJson,
                    IdempotencyKey   = entity.Id.ToString(),
                    Status           = "pending",
                    NextAttemptAtUtc = DateTime.UtcNow
                });
            }
        }
        else
        {
            entity.RowVersion++;
        }

        audit.Record(isFinal ? "approval.request.approve" : "approval.request.approve_partial",
            actor.UserId, actor.Email, "ApprovalRequest", entity.Id.ToString(), request.Reason,
            after: new { approvedCount, entity.RequiredApprovals, entity.Status }, approvalId: entity.Id, ipAddress: ipAddress);

        await db.SaveChangesAsync(ct);

        if (isFinal && ApprovalRouting.IsMerchantKybApprove(entity.ActionType))
            await ApplyMerchantKybApproveAsync(entity, authorizationHeader, correlationId, ct);

        if (isFinal && ApprovalRouting.IsFrozen(entity.ActionType))
            await ApplyMerchantSettingsLimitIncreaseAsync(entity, actor, ct);

        if (isFinal && applier is not null)
            await RunApplierAsync(entity, applier, actor, ct);

        return ToDto(entity);
    }

    public async Task<ApprovalDto> RejectAsync(Guid id, DecideApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
        => await CloseWithDecisionAsync(id, request, actor, caller, ipAddress, "rejected", ct);

    public async Task<ApprovalDto> RequestChangesAsync(Guid id, DecideApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);
        if (entity.RequestedBy == actor.UserId)
            throw new DomainException(403, "approval.self_review_forbidden",
                "You cannot request changes on your own request. Cancel it instead.");
        return await CloseWithDecisionAsync(id, request, actor, caller, ipAddress, "changes_requested", ct);
    }

    private async Task<ApprovalDto> CloseWithDecisionAsync(
        Guid id, DecideApprovalRequest request, Actor actor, CallerContext caller, string? ipAddress, string outcome, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);
        var verb = outcome == "rejected" ? "reject" : "request changes on";

        if (entity.Status != "pending")
            throw new DomainException(409, "state.invalid_transition", $"Cannot {verb} a request in '{entity.Status}' status.");

        if (entity.RowVersion != request.RowVersion)
            throw new DomainException(409, "approval.conflict", "The request was modified. Reload and try again.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainException(400, "approval.reason_required", "A reason is required.");

        // The requester withdraws through Cancel; any other decider must be allowed by the policy.
        if (entity.RequestedBy != actor.UserId)
            await EnforceDeciderAsync(entity, caller, ct);

        db.ApprovalDecisions.Add(new ApprovalDecision
        {
            ApprovalId   = entity.Id,
            DecidedBy    = actor.UserId,
            Decision     = outcome,
            Reason       = request.Reason,
            DecidedAtUtc = DateTime.UtcNow,
            IpAddress    = ipAddress
        });

        entity.Status = outcome;
        entity.RowVersion++;

        await RevertAsync(entity, outcome, ct);
        audit.Record($"approval.request.{(outcome == "rejected" ? "reject" : "request_changes")}",
            actor.UserId, actor.Email, "ApprovalRequest", entity.Id.ToString(), request.Reason,
            approvalId: entity.Id, ipAddress: ipAddress);

        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<ApprovalDto> CancelAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);

        if (entity.Status != "pending")
            throw new DomainException(409, "state.invalid_transition", $"Cannot cancel a request in '{entity.Status}' status.");

        if (entity.RequestedBy != actor.UserId)
            throw new DomainException(403, "approval.forbidden", "Only the requester can cancel this request.");

        db.ApprovalDecisions.Add(new ApprovalDecision
        {
            ApprovalId   = entity.Id,
            DecidedBy    = actor.UserId,
            Decision     = "cancelled",
            DecidedAtUtc = DateTime.UtcNow
        });

        entity.Status     = "cancelled";
        entity.RowVersion++;

        await RevertAsync(entity, "cancelled", ct);
        audit.Record("approval.request.cancel", actor.UserId, actor.Email, "ApprovalRequest", entity.Id.ToString(),
            approvalId: entity.Id);

        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    public async Task<ApprovalDto> RetryExecutionAsync(Guid id, Actor actor, CancellationToken ct)
    {
        var entity = await LoadAsync(id, ct);

        if (entity.Status != "approved")
            throw new DomainException(409, "state.invalid_transition", "Only approved requests can be retried.");

        if (entity.ExecutionState != "failed")
            throw new DomainException(409, "state.invalid_transition", $"Cannot retry execution in '{entity.ExecutionState}' state.");

        entity.ExecutionState = "applying";
        entity.LastError      = null;
        entity.RowVersion++;

        audit.Record("approval.execution.retry", actor.UserId, actor.Email, "ApprovalRequest", entity.Id.ToString(),
            approvalId: entity.Id);

        var applier = FindApplier(entity.ActionType);
        if (applier is not null)
        {
            await db.SaveChangesAsync(ct);
            await RunApplierAsync(entity, applier, actor, ct);
            return ToDto(entity);
        }

        var existingOutbox = await db.AdminOutbox
            .FirstOrDefaultAsync(o => o.ApprovalId == entity.Id, ct);

        if (existingOutbox is not null)
        {
            existingOutbox.Status           = "pending";
            existingOutbox.NextAttemptAtUtc = DateTime.UtcNow;
            existingOutbox.Attempts         = 0;
            existingOutbox.LastError        = null;
        }
        else
        {
            db.AdminOutbox.Add(new AdminOutbox
            {
                ApprovalId       = entity.Id,
                TargetModule     = entity.TargetModule,
                Endpoint         = ApprovalRouting.BuildEndpoint(entity.ActionType, entity.TargetModule, entity.TargetEntityId),
                PayloadJson      = entity.ProposalJson,
                IdempotencyKey   = entity.Id.ToString(),
                Status           = "pending",
                NextAttemptAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<ApprovalRequest> LoadAsync(Guid id, CancellationToken ct) =>
        await db.ApprovalRequests
            .Include(a => a.Decisions)
            .FirstOrDefaultAsync(a => a.Id == id, ct)
        ?? throw new DomainException(404, "approval.not_found", "Approval request not found.");

    private IApprovalEffectApplier? FindApplier(string actionType) =>
        ApprovalRouting.IsFrozen(actionType) ? null : _appliers.FirstOrDefault(a => a.Handles(actionType));

    private async Task ThrowIfExpiredAsync(ApprovalRequest entity, CancellationToken ct)
    {
        if (entity.ExpiresAtUtc >= DateTime.UtcNow) return;

        entity.Status = "expired";
        await RevertAsync(entity, "expired", ct);
        await db.SaveChangesAsync(ct);
        throw new DomainException(410, "approval.expired", "This approval request has expired.");
    }

    /// <summary>
    /// Policy rules for whoever approves, rejects or requests changes. The policy captured at
    /// creation wins, so editing a policy never changes the rules of a request in flight.
    /// </summary>
    private async Task EnforceDeciderAsync(ApprovalRequest entity, CallerContext caller, CancellationToken ct)
    {
        if (ApprovalRouting.IsFrozen(entity.ActionType)) return;

        var policy = ReadSnapshot(entity.PolicySnapshot);
        if (policy is null)
        {
            var live = await db.ApprovalPolicies.AsNoTracking()
                .FirstOrDefaultAsync(p => p.ActionType == entity.ActionType && p.IsActive, ct);
            policy = live is null ? null : ToSnapshot(live);
        }
        if (policy is null) return;

        if (!caller.Has(policy.ApproverPermission))
            throw new DomainException(403, "approval.approver_permission_missing",
                $"Deciding '{entity.ActionType}' requires the '{policy.ApproverPermission}' permission.");

        if (policy.ForbiddenSameRole &&
            entity.RequestedByRoles.Any(r => caller.Roles.Contains(r, StringComparer.OrdinalIgnoreCase)))
            throw new DomainException(403, "approval.same_role_forbidden",
                "This policy requires an approver with a different role from the requester.");
    }

    private async Task RevertAsync(ApprovalRequest entity, string outcome, CancellationToken ct)
    {
        var applier = FindApplier(entity.ActionType);
        if (applier is not null)
            await applier.RevertAsync(entity, outcome, ct);
    }

    /// <summary>
    /// Runs a local applier after the decision is committed. If it throws, its partial
    /// changes are discarded and the request is marked failed so it can be retried.
    /// </summary>
    private async Task RunApplierAsync(ApprovalRequest entity, IApprovalEffectApplier applier, Actor actor, CancellationToken ct)
    {
        try
        {
            await applier.ApplyAsync(entity, actor, ct);
            if (entity.ExecutionState == "applying")
                entity.ExecutionState = "applied";
            entity.LastError = null;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            DiscardPendingChanges(except: entity);
            entity.ExecutionState = "failed";
            entity.LastError = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
            await db.SaveChangesAsync(ct);
        }
    }

    private void DiscardPendingChanges(ApprovalRequest except)
    {
        foreach (var entry in db.ChangeTracker.Entries().ToList())
        {
            if (ReferenceEquals(entry.Entity, except)) continue;
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
                case EntityState.Modified:
                case EntityState.Deleted:
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    break;
            }
        }
    }

    private static ApprovalPolicySnapshot ToSnapshot(ApprovalPolicy p) => new(
        p.ActionType, p.DisplayName, p.ProposerPermission, p.ApproverPermission, p.RequiredApprovals,
        p.AmountThresholdMinor, p.ExpiryHours, p.StepUpRequired, p.ForbiddenSameRole);

    private static ApprovalPolicySnapshot? ReadSnapshot(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<ApprovalPolicySnapshot>(json); }
        catch (JsonException) { return null; }
    }

    public ApprovalDto ToDto(ApprovalRequest a)
    {
        var local = FindApplier(a.ActionType) is not null;
        return new ApprovalDto(
            a.Id, a.ActionType, a.TargetModule, a.TargetEntityType, a.TargetEntityId,
            a.ProposalJson, a.CurrentJson, a.RiskLevel, a.AmountMinor, a.Currency,
            a.RequestedBy, a.RequestedAtUtc, a.Reason, a.Status, a.ExpiresAtUtc,
            a.RequiredApprovals, a.ExecutionState, a.LastError, a.OwnerVersion,
            a.RowVersion,
            a.Decisions.OrderBy(d => d.DecidedAtUtc)
                .Select(d => new ApprovalDecisionDto(d.Id, d.DecidedBy, d.Decision, d.Reason, d.DecidedAtUtc))
                .ToList(),
            a.Priority,
            a.Decisions.Count(d => d.Decision == "approved"),
            ReadSnapshot(a.PolicySnapshot),
            ApprovalRouting.Mode(a.ActionType, local),
            ApprovalRouting.Endpoint(a.ActionType, a.TargetModule, a.TargetEntityId, local));
    }

    // ── Legacy owner paths (kept byte-for-byte) ──────────────────────────────

    private async Task ApplyMerchantKybApproveAsync(
        ApprovalRequest entity,
        string? authorizationHeader,
        string? correlationId,
        CancellationToken ct)
    {
        if (entity.TargetEntityId is null || entity.TargetEntityId == Guid.Empty)
        {
            entity.ExecutionState = "failed";
            entity.LastError = "Approval is missing TargetEntityId for merchant KYB approve.";
            await db.SaveChangesAsync(ct);
            return;
        }

        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            entity.ExecutionState = "failed";
            entity.LastError = "Missing Authorization header; cannot call Merchant approve.";
            await db.SaveChangesAsync(ct);
            return;
        }

        var reason = string.IsNullOrWhiteSpace(entity.Reason) ? DefaultKybApproveReason : entity.Reason.Trim();
        if (reason.Length < 3) reason = DefaultKybApproveReason;

        var payload = JsonSerializer.Serialize(new { reason });
        var path = $"api/v1/admin/merchants/{entity.TargetEntityId}/approve";

        try
        {
            using var response = await merchantApi.PostAsync(path, payload, authorizationHeader, correlationId, ct);

            if (response.IsSuccessStatusCode)
            {
                entity.ExecutionState = "applied";
                entity.LastError = null;
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                var snippet = error.Length <= 500 ? error : error[..500];
                entity.ExecutionState = (int)response.StatusCode is >= 400 and < 500
                    ? "rejected_by_owner"
                    : "failed";
                entity.LastError = $"{(int)response.StatusCode}: {snippet}";
            }
        }
        catch (Exception ex)
        {
            entity.ExecutionState = "failed";
            entity.LastError = ex.Message.Length <= 500 ? ex.Message : ex.Message[..500];
        }

        await db.SaveChangesAsync(ct);
    }

    private async Task ApplyMerchantSettingsLimitIncreaseAsync(
        ApprovalRequest entity,
        Actor actor,
        CancellationToken ct)
    {
        if (entity.TargetEntityId is null || entity.TargetEntityId == Guid.Empty)
        {
            entity.ExecutionState = "failed";
            entity.LastError = "Approval is missing TargetEntityId for merchant settings.";
            await db.SaveChangesAsync(ct);
            return;
        }

        var merchantId = entity.TargetEntityId.Value;
        var pending = await db.MerchantSettings
            .FirstOrDefaultAsync(s => s.ApprovalRequestId == entity.Id ||
                (s.MerchantId == merchantId && s.Status == "pending_approval"), ct);

        if (pending is not null)
        {
            var now = DateTime.UtcNow;
            var currentActive = await db.MerchantSettings
                .Where(s => s.MerchantId == merchantId && s.Status == "active")
                .ToListAsync(ct);

            foreach (var act in currentActive)
            {
                act.Status        = "retired";
                act.EffectiveToUtc = now;
                act.UpdatedAtUtc  = now;
            }

            pending.Status        = "active";
            pending.ApprovedBy    = actor.UserId;
            pending.ApprovedAtUtc = now;
            pending.UpdatedAtUtc  = now;

            entity.ExecutionState = "applied";
            entity.LastError      = null;
            await db.SaveChangesAsync(ct);
        }
    }
}
