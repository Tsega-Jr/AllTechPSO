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

public interface IMerchantFeeOverrideService
{
    Task<IReadOnlyList<MerchantFeeOverrideDto>> ListAsync(Guid? merchantId, string? status, CancellationToken ct);
    Task<MerchantFeeOverrideDto> GetAsync(Guid id, CancellationToken ct);
    Task<ApprovalDto> RequestAsync(CreateMerchantFeeOverrideRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct);
    Task<MerchantFeeOverrideDto> RevokeAsync(Guid id, FeeReasonRequest request, Actor actor, CancellationToken ct);
}

public class MerchantFeeOverrideService(
    AdminDbContext db,
    IApprovalService approvals,
    IAdminAuditWriter audit) : IMerchantFeeOverrideService
{
    public const string CreateAction = "fee.override.create";

    public async Task<IReadOnlyList<MerchantFeeOverrideDto>> ListAsync(Guid? merchantId, string? status, CancellationToken ct)
    {
        var q = Query();
        if (merchantId is { } m) q = q.Where(o => o.MerchantId == m);
        if (!string.IsNullOrWhiteSpace(status)) q = q.Where(o => o.Status == status);
        var rows = await q.OrderByDescending(o => o.CreatedAtUtc).ToListAsync(ct);
        return rows.Select(ToDto).ToList();
    }

    public async Task<MerchantFeeOverrideDto> GetAsync(Guid id, CancellationToken ct) =>
        ToDto(await Query().FirstOrDefaultAsync(o => o.Id == id, ct)
              ?? throw new DomainException(404, "fee_override.not_found", "Fee override not found."));

    public async Task<ApprovalDto> RequestAsync(
        CreateMerchantFeeOverrideRequest request, Actor actor, CallerContext caller, string? ipAddress, CancellationToken ct)
    {
        if (request.MerchantId == Guid.Empty)
            throw new DomainException(400, "fee_override.merchant_required", "A merchant is required.");
        if (request.OverridePercentageBps is null && request.OverrideFixedAmountMinor is null &&
            request.OverrideMinFeeMinor is null && request.OverrideMaxFeeMinor is null)
            throw new DomainException(400, "fee_override.empty", "Set at least one negotiated value.");
        if (request.OverrideMinFeeMinor is { } mn && request.OverrideMaxFeeMinor is { } mx && mn > mx)
            throw new DomainException(400, "fee_override.invalid", "Minimum fee cannot be greater than the maximum fee.");

        var effectiveFrom = request.EffectiveFromUtc ?? DateTime.UtcNow;
        if (request.ExpiresAtUtc is { } exp && exp <= effectiveFrom)
            throw new DomainException(400, "fee_override.invalid", "The expiry must be after the effective date.");

        var rule = await db.FeeRules.AsNoTracking()
            .Include(r => r.FeePlanVersion).ThenInclude(v => v.FeePlan)
            .FirstOrDefaultAsync(r => r.Id == request.FeeRuleId, ct)
            ?? throw new DomainException(404, "fee_rule.not_found", "Fee rule not found.");

        if (rule.FeePlanVersion.Status != FeeStatuses.Active)
            throw new DomainException(409, "fee_override.rule_not_active", "Overrides can only target a rule in an active version.");

        var duplicate = await db.MerchantFeeOverrides.AnyAsync(o =>
            o.MerchantId == request.MerchantId && o.FeeRuleId == rule.Id &&
            (o.Status == FeeStatuses.PendingApproval || o.Status == FeeStatuses.Active), ct);
        if (duplicate)
            throw new DomainException(409, "fee_override.exists",
                "This merchant already has an active or pending override for this rule. Revoke it first.");

        var entity = new MerchantFeeOverride
        {
            MerchantId               = request.MerchantId,
            MerchantNameSnapshot     = request.MerchantName?.Trim(),
            FeeRuleId                = rule.Id,
            OriginalPercentageBps    = rule.PercentageBps,
            OriginalFixedAmountMinor = rule.FixedAmountMinor,
            OverridePercentageBps    = request.OverridePercentageBps,
            OverrideFixedAmountMinor = request.OverrideFixedAmountMinor,
            OverrideMinFeeMinor      = request.OverrideMinFeeMinor,
            OverrideMaxFeeMinor      = request.OverrideMaxFeeMinor,
            Reason                   = request.Reason.Trim(),
            EffectiveFromUtc         = effectiveFrom,
            ExpiresAtUtc             = request.ExpiresAtUtc,
            Status                   = FeeStatuses.PendingApproval,
            RequestedBy              = actor.UserId
        };
        db.MerchantFeeOverrides.Add(entity);

        var plan = rule.FeePlanVersion.FeePlan;
        var proposal = JsonSerializer.Serialize(new
        {
            merchantId = entity.MerchantId, merchantName = entity.MerchantNameSnapshot,
            plan.PlanCode, rule.FeePlanVersion.VersionNumber, rule = rule.Name,
            percentageBps = entity.OverridePercentageBps, fixedAmountMinor = entity.OverrideFixedAmountMinor,
            minFeeMinor = entity.OverrideMinFeeMinor, maxFeeMinor = entity.OverrideMaxFeeMinor,
            entity.EffectiveFromUtc, entity.ExpiresAtUtc
        }, FeeMapper.Json);
        var current = JsonSerializer.Serialize(new
        {
            merchantId = entity.MerchantId, merchantName = entity.MerchantNameSnapshot,
            plan.PlanCode, rule.FeePlanVersion.VersionNumber, rule = rule.Name,
            rule.PercentageBps, rule.FixedAmountMinor, rule.MinFeeMinor, rule.MaxFeeMinor
        }, FeeMapper.Json);

        var approval = await approvals.StageAsync(new CreateApprovalRequest(
            CreateAction, "admin", "MerchantFeeOverride", entity.Id, proposal, current,
            entity.Reason, RiskLevel: "high", Currency: rule.Currency), actor, caller, ipAddress, ct);

        entity.ApprovalRequestId = approval.Id;
        audit.Record("fee.override.request", actor.UserId, actor.Email, "MerchantFeeOverride", entity.Id.ToString(),
            entity.Reason, after: proposal, approvalId: approval.Id, merchantId: entity.MerchantId, ipAddress: ipAddress);

        await db.SaveChangesAsync(ct);
        return approvals.ToDto(approval);
    }

    public async Task<MerchantFeeOverrideDto> RevokeAsync(Guid id, FeeReasonRequest request, Actor actor, CancellationToken ct)
    {
        var entity = await db.MerchantFeeOverrides
            .Include(o => o.FeeRule).ThenInclude(r => r.FeePlanVersion).ThenInclude(v => v.FeePlan)
            .FirstOrDefaultAsync(o => o.Id == id, ct)
            ?? throw new DomainException(404, "fee_override.not_found", "Fee override not found.");

        if (entity.Status != FeeStatuses.Active)
            throw new DomainException(409, "state.invalid_transition",
                $"Only an active override can be revoked (override is '{entity.Status}'). Pending ones are cancelled from the approval.");

        var now = DateTime.UtcNow;
        entity.Status       = FeeStatuses.Revoked;
        entity.RevokedBy    = actor.UserId;
        entity.RevokedAtUtc = now;
        entity.UpdatedAtUtc = now;

        audit.Record("fee.override.revoke", actor.UserId, actor.Email, "MerchantFeeOverride", entity.Id.ToString(),
            request.Reason, merchantId: entity.MerchantId);
        await db.SaveChangesAsync(ct);
        return ToDto(entity);
    }

    private IQueryable<MerchantFeeOverride> Query() =>
        db.MerchantFeeOverrides.AsNoTracking()
            .Include(o => o.FeeRule).ThenInclude(r => r.FeePlanVersion).ThenInclude(v => v.FeePlan);

    private static MerchantFeeOverrideDto ToDto(MerchantFeeOverride o) => new(
        o.Id, o.MerchantId, o.MerchantNameSnapshot, o.FeeRuleId, o.FeeRule.Name,
        o.FeeRule.FeePlanVersion.FeePlan.PlanCode, o.FeeRule.FeePlanVersion.VersionNumber,
        o.OriginalPercentageBps, o.OriginalFixedAmountMinor, o.OverridePercentageBps, o.OverrideFixedAmountMinor,
        o.OverrideMinFeeMinor, o.OverrideMaxFeeMinor, o.Reason, o.EffectiveFromUtc, o.ExpiresAtUtc, o.Status,
        o.RequestedBy, o.ApprovedBy, o.ApprovedAtUtc, o.ApprovalRequestId, o.CreatedAtUtc);
}
