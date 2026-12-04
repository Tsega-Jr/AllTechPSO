using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Fees.DTOs;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models.Fees;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Fees.Services;

public interface IFeePlanService
{
    Task<IReadOnlyList<FeePlanListItemDto>> ListPlansAsync(string? status, string? search, CancellationToken ct);
    Task<FeePlanDto> GetPlanAsync(Guid id, CancellationToken ct);
    Task<FeePlanDto> CreatePlanAsync(CreateFeePlanRequest request, Actor actor, CancellationToken ct);
    Task<FeePlanDto> UpdatePlanAsync(Guid id, UpdateFeePlanRequest request, Actor actor, CancellationToken ct);
    Task<ApprovalDto> SuspendPlanAsync(Guid id, FeeReasonRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<ApprovalDto> ReinstatePlanAsync(Guid id, FeeReasonRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<FeePlanDto> ArchivePlanAsync(Guid id, FeeReasonRequest request, Actor actor, CancellationToken ct);

    Task<IReadOnlyList<FeePlanVersionSummaryDto>> ListVersionsAsync(Guid planId, CancellationToken ct);
    Task<PagedFeeVersions> VersionHistoryAsync(FeeVersionHistoryFilter filter, CancellationToken ct);
    Task<FeePlanVersionDto> GetVersionAsync(Guid versionId, CancellationToken ct);
    Task<FeePlanVersionDto> CreateVersionAsync(Guid planId, CreateFeePlanVersionRequest request, Actor actor, CancellationToken ct);
    Task<FeePlanVersionDto> UpdateVersionAsync(Guid versionId, UpdateFeePlanVersionRequest request, Actor actor, CancellationToken ct);
    Task DeleteDraftVersionAsync(Guid versionId, Actor actor, CancellationToken ct);
    Task<ApprovalDto> SubmitVersionAsync(Guid versionId, SubmitFeeVersionRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<FeePlanVersionDto> RetireVersionAsync(Guid versionId, FeeReasonRequest request, Actor actor, CancellationToken ct);
    Task<FeeVersionComparisonDto> CompareAsync(Guid planId, Guid fromVersionId, Guid toVersionId, CancellationToken ct);

    Task<FeeRuleDto> AddRuleAsync(Guid versionId, UpsertFeeRuleRequest request, Actor actor, CancellationToken ct);
    Task<FeeRuleDto> UpdateRuleAsync(Guid versionId, Guid ruleId, UpsertFeeRuleRequest request, Actor actor, CancellationToken ct);
    Task DeleteRuleAsync(Guid versionId, Guid ruleId, Actor actor, CancellationToken ct);
}

public class FeePlanService(
    AdminDbContext db,
    IApprovalService approvals,
    IMerchantFeeAssignmentReader assignments,
    IAdminAuditWriter audit) : IFeePlanService
{
    public const string ActivateAction  = "fee.plan.activate";
    public const string SuspendAction   = "fee.plan.suspend";
    public const string ReinstateAction = "fee.plan.reinstate";

    // ── Plans ────────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<FeePlanListItemDto>> ListPlansAsync(string? status, string? search, CancellationToken ct)
    {
        var q = db.FeePlans.AsNoTracking().Include(p => p.Versions).AsQueryable();
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(p => p.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            q = q.Where(p => p.PlanCode.ToLower().Contains(s) || p.Name.ToLower().Contains(s));
        }

        var plans = await q.OrderBy(p => p.Name).ToListAsync(ct);
        return plans.Select(p =>
        {
            var latest = p.Versions.OrderByDescending(v => v.VersionNumber).FirstOrDefault();
            return new FeePlanListItemDto(
                p.Id, p.PlanCode, p.Name, p.Description, p.Status, p.SupportedCurrencies,
                latest?.VersionNumber, latest?.Status,
                p.Versions.Where(v => v.Status == FeeStatuses.Active).Select(v => v.VersionNumber).OrderBy(n => n).ToList(),
                p.CreatedAtUtc, p.UpdatedAtUtc);
        }).ToList();
    }

    public async Task<FeePlanDto> GetPlanAsync(Guid id, CancellationToken ct) =>
        FeeMapper.ToDto(await LoadPlanAsync(id, tracking: false, ct));

    public async Task<FeePlanDto> CreatePlanAsync(CreateFeePlanRequest request, Actor actor, CancellationToken ct)
    {
        var code = request.PlanCode.Trim();
        if (await db.FeePlans.AnyAsync(p => p.PlanCode.ToLower() == code.ToLower(), ct))
            throw new DomainException(409, "fee_plan.code_taken", $"A fee plan with code '{code}' already exists.");

        var plan = new FeePlan
        {
            PlanCode            = code,
            Name                = request.Name.Trim(),
            Description         = request.Description?.Trim(),
            SupportedCurrencies = FeeMapper.NormalizeCodes(request.SupportedCurrencies, upper: true) is { Count: > 0 } c ? c : ["ETB"],
            MerchantCategories  = FeeMapper.NormalizeCodes(request.MerchantCategories, upper: false),
            InternalNotes       = request.InternalNotes?.Trim(),
            Status              = FeeStatuses.Draft,
            CreatedBy           = actor.UserId
        };

        // A plan always starts with an empty V1 draft so rules have somewhere to live.
        plan.Versions.Add(new FeePlanVersion
        {
            VersionNumber = 1,
            Status        = FeeStatuses.Draft,
            ChangeSummary = "Initial version",
            CreatedBy     = actor.UserId
        });

        db.FeePlans.Add(plan);
        audit.Record("fee.plan.create", actor.UserId, actor.Email, "FeePlan", plan.Id.ToString(),
            after: new { plan.PlanCode, plan.Name, plan.SupportedCurrencies });
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(plan);
    }

    public async Task<FeePlanDto> UpdatePlanAsync(Guid id, UpdateFeePlanRequest request, Actor actor, CancellationToken ct)
    {
        var plan = await LoadPlanAsync(id, tracking: true, ct);
        if (plan.Status == FeeStatuses.Archived)
            throw new DomainException(409, "fee_plan.archived", "An archived plan cannot be edited.");

        var before = new { plan.Name, plan.Description, plan.SupportedCurrencies, plan.MerchantCategories, plan.InternalNotes };
        plan.Name                = request.Name.Trim();
        plan.Description         = request.Description?.Trim();
        plan.SupportedCurrencies = FeeMapper.NormalizeCodes(request.SupportedCurrencies, upper: true) is { Count: > 0 } c ? c : plan.SupportedCurrencies;
        plan.MerchantCategories  = FeeMapper.NormalizeCodes(request.MerchantCategories, upper: false);
        plan.InternalNotes       = request.InternalNotes?.Trim();
        plan.UpdatedBy           = actor.UserId;
        plan.UpdatedAtUtc        = DateTime.UtcNow;

        audit.Record("fee.plan.update", actor.UserId, actor.Email, "FeePlan", plan.Id.ToString(), before: before,
            after: new { plan.Name, plan.Description, plan.SupportedCurrencies, plan.MerchantCategories, plan.InternalNotes });
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(plan);
    }

    /// <summary>Raises a <c>fee.plan.suspend</c> approval; the plan stays active until it is approved.</summary>
    public Task<ApprovalDto> SuspendPlanAsync(Guid id, FeeReasonRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
        => RequestPlanStatusChangeAsync(id, SuspendAction, FeeStatuses.Active, FeeStatuses.Suspended, request, actor, caller, ipAddress, ct);

    /// <summary>Raises a <c>fee.plan.reinstate</c> approval; the plan stays suspended until it is approved.</summary>
    public Task<ApprovalDto> ReinstatePlanAsync(Guid id, FeeReasonRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
        => RequestPlanStatusChangeAsync(id, ReinstateAction, FeeStatuses.Suspended, FeeStatuses.Active, request, actor, caller, ipAddress, ct);

    private async Task<ApprovalDto> RequestPlanStatusChangeAsync(
        Guid id, string action, string from, string to, FeeReasonRequest request,
        Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        var plan = await LoadPlanAsync(id, tracking: false, ct);
        var verb = action == SuspendAction ? "suspended" : "reactivated";
        if (plan.Status != from)
            throw new DomainException(409, "state.invalid_transition",
                $"Only {(from == FeeStatuses.Active ? "an active" : "a suspended")} plan can be {verb} (plan is '{plan.Status}').");

        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new DomainException(400, "fee.reason_required", "A reason is required.");

        var pending = await db.ApprovalRequests.AsNoTracking()
            .AnyAsync(a => a.TargetEntityId == plan.Id && a.Status == "pending" &&
                           (a.ActionType == SuspendAction || a.ActionType == ReinstateAction), ct);
        if (pending)
            throw new DomainException(409, "fee_plan.change_pending",
                "A suspension or reactivation request for this plan is already waiting for approval.");

        var proposal = JsonSerializer.Serialize(new { plan.PlanCode, planName = plan.Name, status = to }, FeeMapper.Json);
        var current  = JsonSerializer.Serialize(new { plan.PlanCode, planName = plan.Name, status = plan.Status }, FeeMapper.Json);

        var approval = await approvals.StageAsync(new CreateApprovalRequest(
            action, "admin", "FeePlan", plan.Id, proposal, current, request.Reason.Trim(), RiskLevel: "high"),
            actor, caller, ipAddress, ct);

        audit.Record($"{action}.request", actor.UserId, actor.Email, "FeePlan", plan.Id.ToString(), request.Reason,
            after: new { plan.PlanCode, from, to }, approvalId: approval.Id, ipAddress: ipAddress);

        await db.SaveChangesAsync(ct);
        return approvals.ToDto(approval);
    }

    public async Task<FeePlanDto> ArchivePlanAsync(Guid id, FeeReasonRequest request, Actor actor, CancellationToken ct)
    {
        var plan = await LoadPlanAsync(id, tracking: true, ct);
        if (plan.Status == FeeStatuses.Archived)
            throw new DomainException(409, "state.invalid_transition", "The plan is already archived.");
        if (plan.Versions.Any(v => v.Status is FeeStatuses.Active or FeeStatuses.Scheduled or FeeStatuses.PendingApproval))
            throw new DomainException(409, "fee_plan.has_live_versions",
                "Retire active and scheduled versions, and resolve pending approvals, before archiving the plan.");

        plan.Status = FeeStatuses.Archived;
        plan.UpdatedBy = actor.UserId;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        audit.Record("fee.plan.archive", actor.UserId, actor.Email, "FeePlan", plan.Id.ToString(), request.Reason);
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(plan);
    }

    // ── Versions ─────────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<FeePlanVersionSummaryDto>> ListVersionsAsync(Guid planId, CancellationToken ct)
    {
        var plan = await LoadPlanAsync(planId, tracking: false, ct);
        return plan.Versions.OrderByDescending(v => v.VersionNumber).Select(FeeMapper.ToSummary).ToList();
    }

    public async Task<PagedFeeVersions> VersionHistoryAsync(FeeVersionHistoryFilter filter, CancellationToken ct)
    {
        var q = db.FeePlanVersions.AsNoTracking().Include(v => v.FeePlan).AsQueryable();
        if (filter.FeePlanId is { } planId) q = q.Where(v => v.FeePlanId == planId);
        if (!string.IsNullOrWhiteSpace(filter.Status)) q = q.Where(v => v.Status == filter.Status);
        if (filter.CreatedBy is { } cb) q = q.Where(v => v.CreatedBy == cb);
        if (filter.ApprovedBy is { } ab) q = q.Where(v => v.ApprovedBy == ab);
        if (filter.From is { } from) q = q.Where(v => v.CreatedAtUtc >= from);
        if (filter.To is { } to) q = q.Where(v => v.CreatedAtUtc <= to);

        var page = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var total = await q.CountAsync(ct);
        var rows = await q
            .OrderByDescending(v => v.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new FeeVersionHistoryItemDto(
                v.Id, v.FeePlanId, v.FeePlan.PlanCode, v.FeePlan.Name, v.VersionNumber, v.Status,
                v.EffectiveFromUtc, v.EffectiveToUtc, v.Rules.Count, v.CreatedBy, v.CreatedAtUtc,
                v.ApprovedBy, v.ApprovedAtUtc, v.ApprovalRequestId))
            .ToListAsync(ct);

        return new PagedFeeVersions(rows, total, page, pageSize, (int)Math.Ceiling(total / (double)pageSize));
    }

    public async Task<FeePlanVersionDto> GetVersionAsync(Guid versionId, CancellationToken ct) =>
        FeeMapper.ToDto(await LoadVersionAsync(versionId, tracking: false, ct));

    public async Task<FeePlanVersionDto> CreateVersionAsync(Guid planId, CreateFeePlanVersionRequest request, Actor actor, CancellationToken ct)
    {
        var plan = await db.FeePlans
            .Include(p => p.Versions).ThenInclude(v => v.Rules)
            .FirstOrDefaultAsync(p => p.Id == planId, ct)
            ?? throw new DomainException(404, "fee_plan.not_found", "Fee plan not found.");

        if (plan.Status == FeeStatuses.Archived)
            throw new DomainException(409, "fee_plan.archived", "An archived plan cannot get new versions.");

        var openDraft = plan.Versions.FirstOrDefault(v => v.Status is FeeStatuses.Draft or FeeStatuses.PendingApproval);
        if (openDraft is not null)
            throw new DomainException(409, "fee_version.draft_exists",
                $"Version {openDraft.VersionNumber} is still {openDraft.Status.Replace('_', ' ')}. Finish or discard it first.");

        FeePlanVersion? source;
        if (request.BasedOnVersionId is { } baseId)
        {
            source = plan.Versions.FirstOrDefault(v => v.Id == baseId)
                ?? throw new DomainException(404, "fee_version.not_found", "The version to copy does not belong to this plan.");
        }
        else
        {
            source = plan.Versions.Where(v => v.Status == FeeStatuses.Active).MaxBy(v => v.VersionNumber)
                  ?? plan.Versions.MaxBy(v => v.VersionNumber);
        }

        var version = new FeePlanVersion
        {
            FeePlanId        = plan.Id,
            VersionNumber    = (plan.Versions.Count == 0 ? 0 : plan.Versions.Max(v => v.VersionNumber)) + 1,
            BasedOnVersionId = source?.Id,
            Status           = FeeStatuses.Draft,
            ChangeSummary    = request.ChangeSummary?.Trim(),
            CreatedBy        = actor.UserId
        };
        foreach (var rule in source?.Rules ?? [])
            version.Rules.Add(FeeMapper.CopyRule(rule));

        db.FeePlanVersions.Add(version);
        audit.Record("fee.version.create", actor.UserId, actor.Email, "FeePlanVersion", version.Id.ToString(),
            after: new { plan.PlanCode, version.VersionNumber, basedOn = source?.VersionNumber, rules = version.Rules.Count });
        await db.SaveChangesAsync(ct);

        version.FeePlan = plan;
        return FeeMapper.ToDto(version);
    }

    public async Task<FeePlanVersionDto> UpdateVersionAsync(Guid versionId, UpdateFeePlanVersionRequest request, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);
        if (version.RowVersion != request.RowVersion)
            throw new DomainException(409, "fee_version.conflict", "The version was changed by someone else. Reload and try again.");

        version.ChangeSummary    = request.ChangeSummary?.Trim();
        version.EffectiveFromUtc = request.EffectiveFromUtc;
        version.UpdatedAtUtc     = DateTime.UtcNow;
        version.RowVersion++;
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(version);
    }

    public async Task DeleteDraftVersionAsync(Guid versionId, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);

        db.FeePlanVersions.Remove(version);
        audit.Record("fee.version.discard", actor.UserId, actor.Email, "FeePlanVersion", version.Id.ToString(),
            before: new { version.FeePlan.PlanCode, version.VersionNumber });
        await db.SaveChangesAsync(ct);
    }

    public async Task<ApprovalDto> SubmitVersionAsync(
        Guid versionId, SubmitFeeVersionRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);

        if (version.RowVersion != request.RowVersion)
            throw new DomainException(409, "fee_version.conflict", "The version was changed by someone else. Reload and try again.");
        if (version.FeePlan.Status is FeeStatuses.Suspended or FeeStatuses.Archived)
            throw new DomainException(409, "fee_plan.not_usable", $"The plan is {version.FeePlan.Status}; versions cannot be submitted.");
        if (version.Rules.Count == 0)
            throw new DomainException(400, "fee_version.no_rules", "Add at least one rule before submitting.");

        foreach (var rule in version.Rules) FeeRuleValidator.Validate(rule);
        FeeRuleValidator.EnsureNoConflicts(version.Rules.ToList());

        var effectiveFrom = request.EffectiveFromUtc ?? version.EffectiveFromUtc;
        if (effectiveFrom is { } ef && ef < DateTime.UtcNow.AddMinutes(-5))
            throw new DomainException(400, "fee_version.effective_in_past", "The effective date cannot be in the past.");

        var plan = version.FeePlan;
        var current = await db.FeePlanVersions.AsNoTracking().Include(v => v.Rules)
            .Where(v => v.FeePlanId == plan.Id && v.Status == FeeStatuses.Active)
            .OrderByDescending(v => v.VersionNumber)
            .FirstOrDefaultAsync(ct);

        var now = DateTime.UtcNow;
        version.Snapshot         = FeeMapper.SnapshotRules(version.Rules);
        version.EffectiveFromUtc = effectiveFrom;
        version.Status           = FeeStatuses.PendingApproval;
        version.SubmittedBy      = actor.UserId;
        version.SubmittedAtUtc   = now;
        version.UpdatedAtUtc     = now;
        version.RowVersion++;

        var proposal = JsonSerializer.Serialize(new
        {
            plan.PlanCode, planName = plan.Name, version.VersionNumber, effectiveFromUtc = effectiveFrom,
            version.ChangeSummary, rules = JsonDocument.Parse(version.Snapshot).RootElement
        }, FeeMapper.Json);

        var currentJson = current is null
            ? "{}"
            : JsonSerializer.Serialize(new
            {
                plan.PlanCode, planName = plan.Name, current.VersionNumber, effectiveFromUtc = current.EffectiveFromUtc,
                current.ChangeSummary,
                rules = JsonDocument.Parse(current.Snapshot ?? FeeMapper.SnapshotRules(current.Rules)).RootElement
            }, FeeMapper.Json);

        var approval = await approvals.StageAsync(new CreateApprovalRequest(
            ActivateAction, "admin", "FeePlanVersion", version.Id,
            proposal, currentJson, request.Reason.Trim(), RiskLevel: "high"), actor, caller, ipAddress, ct);

        version.ApprovalRequestId = approval.Id;
        audit.Record("fee.version.submit", actor.UserId, actor.Email, "FeePlanVersion", version.Id.ToString(),
            request.Reason, after: new { plan.PlanCode, version.VersionNumber, effectiveFrom }, approvalId: approval.Id,
            ipAddress: ipAddress);

        await db.SaveChangesAsync(ct);
        return approvals.ToDto(approval);
    }

    public async Task<FeePlanVersionDto> RetireVersionAsync(Guid versionId, FeeReasonRequest request, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        if (version.Status is not (FeeStatuses.Active or FeeStatuses.Scheduled))
            throw new DomainException(409, "state.invalid_transition", $"Only active or scheduled versions can be retired (version is '{version.Status}').");

        // Merchant.Api owns assignments; never retire a version merchants still use.
        var assigned = await assignments.CountActiveForVersionAsync(version.Id, ct);
        if (assigned > 0)
            throw new DomainException(409, "fee_version.in_use",
                $"{assigned} merchant(s) are still assigned to this version. Move them to another version first.");

        var now = DateTime.UtcNow;
        version.Status         = FeeStatuses.Retired;
        version.EffectiveToUtc = now;
        version.UpdatedAtUtc   = now;
        version.RowVersion++;

        audit.Record("fee.version.retire", actor.UserId, actor.Email, "FeePlanVersion", version.Id.ToString(), request.Reason,
            after: new { version.FeePlan.PlanCode, version.VersionNumber });
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(version);
    }

    public async Task<FeeVersionComparisonDto> CompareAsync(Guid planId, Guid fromVersionId, Guid toVersionId, CancellationToken ct)
    {
        var versions = await db.FeePlanVersions.AsNoTracking().Include(v => v.Rules)
            .Where(v => v.FeePlanId == planId && (v.Id == fromVersionId || v.Id == toVersionId))
            .ToListAsync(ct);

        var from = versions.FirstOrDefault(v => v.Id == fromVersionId)
            ?? throw new DomainException(404, "fee_version.not_found", "The 'from' version does not belong to this plan.");
        var to = versions.FirstOrDefault(v => v.Id == toVersionId)
            ?? throw new DomainException(404, "fee_version.not_found", "The 'to' version does not belong to this plan.");

        var fromRules = from.Rules.ToList();
        var toRules = to.Rules.ToList();
        var diffs = new List<FeeRuleDiffDto>();
        var matched = new HashSet<Guid>();

        foreach (var a in fromRules.OrderBy(r => r.Priority).ThenBy(r => r.Name))
        {
            var b = toRules.FirstOrDefault(r => !matched.Contains(r.Id) && FeeRuleValidator.Key(r) == FeeRuleValidator.Key(a))
                 ?? toRules.FirstOrDefault(r => !matched.Contains(r.Id) && r.Name == a.Name);
            if (b is null)
            {
                diffs.Add(new FeeRuleDiffDto(FeeRuleValidator.Key(a), a.Name, "removed", FeeMapper.ToDto(a), null, []));
                continue;
            }

            matched.Add(b.Id);
            var changed = ChangedFields(a, b);
            diffs.Add(new FeeRuleDiffDto(FeeRuleValidator.Key(b), b.Name, changed.Count == 0 ? "unchanged" : "changed",
                FeeMapper.ToDto(a), FeeMapper.ToDto(b), changed));
        }

        foreach (var b in toRules.Where(r => !matched.Contains(r.Id)).OrderBy(r => r.Priority))
            diffs.Add(new FeeRuleDiffDto(FeeRuleValidator.Key(b), b.Name, "added", null, FeeMapper.ToDto(b), []));

        return new FeeVersionComparisonDto(from.Id, from.VersionNumber, to.Id, to.VersionNumber, diffs);
    }

    // ── Rules ────────────────────────────────────────────────────────────────

    public async Task<FeeRuleDto> AddRuleAsync(Guid versionId, UpsertFeeRuleRequest request, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);

        var rule = new FeeRule { FeePlanVersionId = version.Id };
        FeeMapper.Apply(rule, request);
        FeeRuleValidator.Validate(rule);
        FeeRuleValidator.EnsureNoConflicts(version.Rules.Append(rule).ToList());

        db.FeeRules.Add(rule);
        Touch(version);
        audit.Record("fee.rule.create", actor.UserId, actor.Email, "FeeRule", rule.Id.ToString(),
            after: FeeMapper.RuleSnapshot(rule));
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(rule);
    }

    public async Task<FeeRuleDto> UpdateRuleAsync(Guid versionId, Guid ruleId, UpsertFeeRuleRequest request, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);
        var rule = version.Rules.FirstOrDefault(r => r.Id == ruleId)
            ?? throw new DomainException(404, "fee_rule.not_found", "Rule not found in this version.");

        var before = FeeMapper.RuleSnapshot(rule);
        FeeMapper.Apply(rule, request);
        FeeRuleValidator.Validate(rule);
        FeeRuleValidator.EnsureNoConflicts(version.Rules.ToList());

        rule.UpdatedAtUtc = DateTime.UtcNow;
        Touch(version);
        audit.Record("fee.rule.update", actor.UserId, actor.Email, "FeeRule", rule.Id.ToString(),
            before: before, after: FeeMapper.RuleSnapshot(rule));
        await db.SaveChangesAsync(ct);
        return FeeMapper.ToDto(rule);
    }

    public async Task DeleteRuleAsync(Guid versionId, Guid ruleId, Actor actor, CancellationToken ct)
    {
        var version = await LoadVersionAsync(versionId, tracking: true, ct);
        EnsureDraft(version);
        var rule = version.Rules.FirstOrDefault(r => r.Id == ruleId)
            ?? throw new DomainException(404, "fee_rule.not_found", "Rule not found in this version.");

        if (await db.MerchantFeeOverrides.AnyAsync(o => o.FeeRuleId == rule.Id, ct))
            throw new DomainException(409, "fee_rule.has_overrides", "Merchant overrides reference this rule.");

        version.Rules.Remove(rule);
        db.FeeRules.Remove(rule);
        Touch(version);
        audit.Record("fee.rule.delete", actor.UserId, actor.Email, "FeeRule", rule.Id.ToString(),
            before: FeeMapper.RuleSnapshot(rule));
        await db.SaveChangesAsync(ct);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<FeePlan> LoadPlanAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.FeePlans.Include(p => p.Versions).ThenInclude(v => v.Rules).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new DomainException(404, "fee_plan.not_found", "Fee plan not found.");
    }

    private async Task<FeePlanVersion> LoadVersionAsync(Guid id, bool tracking, CancellationToken ct)
    {
        var q = db.FeePlanVersions.Include(v => v.FeePlan).Include(v => v.Rules).AsQueryable();
        if (!tracking) q = q.AsNoTracking();
        return await q.FirstOrDefaultAsync(v => v.Id == id, ct)
            ?? throw new DomainException(404, "fee_version.not_found", "Fee plan version not found.");
    }

    private static void EnsureDraft(FeePlanVersion version)
    {
        if (version.Status != FeeStatuses.Draft)
            throw new DomainException(409, "fee_version.immutable",
                $"Version {version.VersionNumber} is {version.Status.Replace('_', ' ')} and cannot be changed. Create a new version instead.");
    }

    private static void Touch(FeePlanVersion version)
    {
        version.UpdatedAtUtc = DateTime.UtcNow;
        version.RowVersion++;
    }

    private static List<string> ChangedFields(FeeRule a, FeeRule b)
    {
        var fields = new List<string>();
        void Check(string name, object? x, object? y) { if (!Equals(x, y)) fields.Add(name); }
        Check("name", a.Name, b.Name);
        Check("transactionType", a.TransactionType, b.TransactionType);
        Check("paymentMethod", a.PaymentMethod, b.PaymentMethod);
        Check("providerCode", a.ProviderCode, b.ProviderCode);
        Check("currency", a.Currency, b.Currency);
        Check("calculationType", a.CalculationType, b.CalculationType);
        Check("percentageBps", a.PercentageBps, b.PercentageBps);
        Check("fixedAmountMinor", a.FixedAmountMinor, b.FixedAmountMinor);
        Check("minFeeMinor", a.MinFeeMinor, b.MinFeeMinor);
        Check("maxFeeMinor", a.MaxFeeMinor, b.MaxFeeMinor);
        Check("tiers", a.Tiers, b.Tiers);
        Check("feeBearer", a.FeeBearer, b.FeeBearer);
        Check("priority", a.Priority, b.Priority);
        Check("effectiveFromUtc", a.EffectiveFromUtc, b.EffectiveFromUtc);
        Check("effectiveToUtc", a.EffectiveToUtc, b.EffectiveToUtc);
        Check("status", a.Status, b.Status);
        return fields;
    }
}
