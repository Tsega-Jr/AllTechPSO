using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;
using AllTech.Shared.Http;

namespace AllTech.Admin.Implementation.Fees.Services;

/// <summary>
/// Applies approved fee changes inside Admin. Nothing is sent to Payment: Admin's fee
/// catalog is the system of record and a Payment sync is a separate, later piece of work.
/// </summary>
public class FeeApprovalApplier(AdminDbContext db, IAdminAuditWriter audit) : IApprovalEffectApplier
{
    private static readonly HashSet<string> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        FeePlanService.ActivateAction,
        FeePlanService.SuspendAction,
        FeePlanService.ReinstateAction,
        MerchantFeeOverrideService.CreateAction,
        ProviderFeeService.ActivateAction
    };

    public bool Handles(string actionType) => Actions.Contains(actionType);

    public async Task ApplyAsync(ApprovalRequest approval, Actor approver, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        switch (approval.ActionType)
        {
            case FeePlanService.ActivateAction:
            {
                var version = await db.FeePlanVersions.Include(v => v.FeePlan)
                    .FirstOrDefaultAsync(v => v.Id == approval.TargetEntityId, ct)
                    ?? throw new InvalidOperationException("The fee plan version no longer exists.");
                EnsureLinked(version.Status, version.ApprovalRequestId, approval);

                version.ApprovedBy       = approver.UserId;
                version.ApprovedAtUtc    = now;
                version.EffectiveFromUtc ??= now;
                version.Status           = version.EffectiveFromUtc > now ? FeeStatuses.Scheduled : FeeStatuses.Active;
                version.UpdatedAtUtc     = now;
                version.RowVersion++;

                if (version.Status == FeeStatuses.Active && version.FeePlan.Status == FeeStatuses.Draft)
                {
                    version.FeePlan.Status = FeeStatuses.Active;
                    version.FeePlan.UpdatedAtUtc = now;
                }

                audit.Record("fee.version.activate", approver.UserId, approver.Email, "FeePlanVersion", version.Id.ToString(),
                    approval.Reason, after: new { version.FeePlan.PlanCode, version.VersionNumber, version.Status, version.EffectiveFromUtc },
                    approvalId: approval.Id);
                break;
            }

            case FeePlanService.SuspendAction:
            case FeePlanService.ReinstateAction:
            {
                var suspend = approval.ActionType == FeePlanService.SuspendAction;
                var (from, to) = suspend
                    ? (FeeStatuses.Active, FeeStatuses.Suspended)
                    : (FeeStatuses.Suspended, FeeStatuses.Active);

                var plan = await db.FeePlans.FirstOrDefaultAsync(p => p.Id == approval.TargetEntityId, ct)
                    ?? throw new InvalidOperationException("The fee plan no longer exists.");
                if (plan.Status != from)
                    throw new InvalidOperationException(
                        $"The plan is '{plan.Status}', not '{from}'; it was not {(suspend ? "suspended" : "reactivated")}.");

                plan.Status       = to;
                plan.UpdatedBy    = approver.UserId;
                plan.UpdatedAtUtc = now;

                audit.Record(suspend ? "fee.plan.suspend" : "fee.plan.reinstate", approver.UserId, approver.Email,
                    "FeePlan", plan.Id.ToString(), approval.Reason,
                    before: new { status = from }, after: new { plan.PlanCode, status = to }, approvalId: approval.Id);
                break;
            }

            case MerchantFeeOverrideService.CreateAction:
            {
                var entity = await db.MerchantFeeOverrides.FirstOrDefaultAsync(o => o.Id == approval.TargetEntityId, ct)
                    ?? throw new InvalidOperationException("The fee override no longer exists.");
                EnsureLinked(entity.Status, entity.ApprovalRequestId, approval);

                entity.Status        = FeeStatuses.Active;
                entity.ApprovedBy    = approver.UserId;
                entity.ApprovedAtUtc = now;
                entity.UpdatedAtUtc  = now;

                audit.Record("fee.override.activate", approver.UserId, approver.Email, "MerchantFeeOverride", entity.Id.ToString(),
                    approval.Reason, approvalId: approval.Id, merchantId: entity.MerchantId);
                break;
            }

            case ProviderFeeService.ActivateAction:
            {
                var schedule = await db.ProviderFeeSchedules.FirstOrDefaultAsync(s => s.Id == approval.TargetEntityId, ct)
                    ?? throw new InvalidOperationException("The provider fee schedule no longer exists.");
                EnsureLinked(schedule.Status, schedule.ApprovalRequestId, approval);

                schedule.ApprovedBy       = approver.UserId;
                schedule.ApprovedAtUtc    = now;
                schedule.EffectiveFromUtc ??= now;
                schedule.UpdatedAtUtc     = now;
                schedule.RowVersion++;

                if (schedule.EffectiveFromUtc > now)
                {
                    schedule.Status = FeeStatuses.Scheduled;
                }
                else
                {
                    await ActivateProviderScheduleAsync(db, schedule, now, ct);
                }

                audit.Record("provider_fee.schedule.activate", approver.UserId, approver.Email, "ProviderFeeSchedule",
                    schedule.Id.ToString(), approval.Reason,
                    after: new { schedule.ProviderCode, schedule.VersionNumber, schedule.Status }, approvalId: approval.Id);
                break;
            }

            default:
                throw new InvalidOperationException($"Unsupported fee action '{approval.ActionType}'.");
        }

        approval.ExecutionState = "applied";
    }

    public async Task RevertAsync(ApprovalRequest approval, string outcome, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        switch (approval.ActionType)
        {
            case FeePlanService.ActivateAction:
            {
                var version = await db.FeePlanVersions.FirstOrDefaultAsync(v => v.Id == approval.TargetEntityId, ct);
                if (version is null || version.Status != FeeStatuses.PendingApproval || version.ApprovalRequestId != approval.Id) return;

                // Back to an editable draft; the closed approval keeps the history.
                version.Status            = FeeStatuses.Draft;
                version.ApprovalRequestId = null;
                version.Snapshot          = null;
                version.SubmittedBy       = null;
                version.SubmittedAtUtc    = null;
                version.UpdatedAtUtc      = now;
                version.RowVersion++;
                break;
            }

            case MerchantFeeOverrideService.CreateAction:
            {
                var entity = await db.MerchantFeeOverrides.FirstOrDefaultAsync(o => o.Id == approval.TargetEntityId, ct);
                if (entity is null || entity.Status != FeeStatuses.PendingApproval || entity.ApprovalRequestId != approval.Id) return;
                entity.Status       = FeeStatuses.Rejected;
                entity.UpdatedAtUtc = now;
                break;
            }

            case ProviderFeeService.ActivateAction:
            {
                var schedule = await db.ProviderFeeSchedules.FirstOrDefaultAsync(s => s.Id == approval.TargetEntityId, ct);
                if (schedule is null || schedule.Status != FeeStatuses.PendingApproval || schedule.ApprovalRequestId != approval.Id) return;
                schedule.Status            = FeeStatuses.Draft;
                schedule.ApprovalRequestId = null;
                schedule.SubmittedBy       = null;
                schedule.SubmittedAtUtc    = null;
                schedule.UpdatedAtUtc      = now;
                schedule.RowVersion++;
                break;
            }
        }

        audit.Record($"fee.approval.{outcome}", null, null, approval.TargetEntityType, approval.TargetEntityId?.ToString(),
            approvalId: approval.Id, actorType: "system");
    }

    /// <summary>Makes a provider schedule active and retires the one it replaces.</summary>
    internal static async Task ActivateProviderScheduleAsync(AdminDbContext db, ProviderFeeSchedule schedule, DateTime now, CancellationToken ct)
    {
        var previous = await db.ProviderFeeSchedules
            .Where(s => s.ProviderCode == schedule.ProviderCode && s.Status == FeeStatuses.Active && s.Id != schedule.Id)
            .ToListAsync(ct);
        foreach (var p in previous)
        {
            p.Status         = FeeStatuses.Retired;
            p.EffectiveToUtc = now;
            p.UpdatedAtUtc   = now;
        }
        schedule.Status = FeeStatuses.Active;
    }

    private static void EnsureLinked(string status, Guid? approvalRequestId, ApprovalRequest approval)
    {
        if (status != FeeStatuses.PendingApproval || approvalRequestId != approval.Id)
            throw new InvalidOperationException(
                $"The target is '{status}' and is not waiting on this approval; nothing was activated.");
    }
}
