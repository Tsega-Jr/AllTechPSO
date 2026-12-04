using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Approvals.Services;
using AllTech.Admin.Implementation.Fees.DTOs;
using AllTech.Admin.Implementation.Fees.Services;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

/// <summary>
/// Approval policy enforcement, local appliers (fees, policy changes) and the fee lifecycle.
/// </summary>
public class AdminApprovalWorkflowTests
{
    private static readonly Actor Maker = new(Guid.NewGuid(), "maker@alltech.et");
    private static readonly Actor Checker = new(Guid.NewGuid(), "checker@alltech.et");
    private static readonly Actor SecondChecker = new(Guid.NewGuid(), "checker2@alltech.et");

    private static readonly CallerContext Editor =
        new(["operations"], ["configuration.view", "configuration.edit", "configuration.create", "merchants.view", "merchants.edit"]);
    private static readonly CallerContext Approver =
        new(["finance_manager"], ["configuration.view", "configuration.approve", "merchants.approve"]);
    private static readonly CallerContext ApproverSameRole =
        new(["operations"], ["configuration.view", "configuration.approve", "merchants.approve"]);
    private static readonly CallerContext Finance =
        new(["finance"], ["payments.view", "settlement.view", "settlement.manage"]);

    /// <summary>Identity's directory is not under test here: report enough eligible approvers.</summary>
    private sealed class PermissiveApproverCapacity : IApproverCapacityService
    {
        public Task<ApproverCapacityDto> CheckAsync(
            string proposerPermission,
            string approverPermission,
            int requiredApprovals,
            bool forbiddenSameRole,
            long? amountThresholdMinor,
            string? authorizationHeader,
            CancellationToken ct) =>
            Task.FromResult(new ApproverCapacityDto(ApproverCapacityDto.Ok, 2, 2, requiredApprovals, requiredApprovals, Array.Empty<string>()));
    }

    private sealed class Harness
    {
        public required AdminDbContext Db { get; init; }
        public required ApprovalService Approvals { get; init; }
        public required FeePlanService Fees { get; init; }
        public required ApprovalPolicyService Policies { get; init; }
        public required MerchantFeeOverrideService Overrides { get; init; }
    }

    private static Harness Create(IMerchantOwnerClient? merchantOwner = null)
    {
        var db = new AdminDbContext(new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        var audit = new AdminAuditWriter(db);
        var appliers = new IApprovalEffectApplier[]
        {
            new FeeApprovalApplier(db, audit),
            new ApprovalPolicyChangeApplier(db, audit)
        };
        var approvals = new ApprovalService(db, new NoMerchantApi(), appliers, audit);
        var reader = new MerchantFeeAssignmentReader(merchantOwner ?? new UnavailableMerchantOwner());
        return new Harness
        {
            Db = db,
            Approvals = approvals,
            Fees = new FeePlanService(db, approvals, reader, audit),
            Policies = new ApprovalPolicyService(db, approvals, new EnoughApprovers(), appliers),
            Overrides = new MerchantFeeOverrideService(db, approvals, audit)
        };
    }

    private static async Task SeedPolicyAsync(AdminDbContext db, string action, string proposer, string approver,
        int required = 1, bool forbidSameRole = false, string module = "admin")
    {
        db.ApprovalPolicies.Add(new ApprovalPolicy
        {
            ActionType = action, ProposerPermission = proposer, ApproverPermission = approver,
            RequiredApprovals = required, ExpiryHours = 72, ForbiddenSameRole = forbidSameRole,
            TargetModule = module, DisplayName = action, IsActive = true
        });
        await db.SaveChangesAsync();
    }

    private static UpsertFeeRuleRequest CardRule(int bps = 180, int priority = 100, string name = "Card processing") =>
        new(name, "payment", "card", null, "ETB", "percentage", bps, null, 200, 5000, null, "merchant", priority, null, null, null);

    private static async Task<(FeePlanDto Plan, FeePlanVersionDto Version)> DraftPlanWithRuleAsync(Harness h)
    {
        var plan = await h.Fees.CreatePlanAsync(new CreateFeePlanRequest("STANDARD_ETB", "Standard", null, ["etb"], null, null), Maker, default);
        var versionId = plan.Versions.Single().Id;
        await h.Fees.AddRuleAsync(versionId, CardRule(), Maker, default);
        return (plan, await h.Fees.GetVersionAsync(versionId, default));
    }

    private static async Task<ApprovalDto> SubmitAsync(Harness h, FeePlanVersionDto version) =>
        await h.Fees.SubmitVersionAsync(version.Id, new SubmitFeeVersionRequest("Launch standard pricing", null, version.RowVersion),
            Maker, Editor, null, default);

    // ── Policy enforcement ───────────────────────────────────────────────────

    [Fact]
    public async Task Create_UsesPolicyRequiredApprovalsAndExpiry()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", required: 2, module: "merchant");

        var dto = await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "Repeated chargebacks"), Maker, Editor, null, default);

        Assert.Equal(2, dto.RequiredApprovals);
        Assert.NotNull(dto.Policy);
        Assert.Equal("merchants.approve", dto.Policy!.ApproverPermission);
        Assert.InRange((dto.ExpiresAtUtc - DateTime.UtcNow).TotalHours, 71, 72.1);
    }

    [Fact]
    public async Task Create_RequesterWithoutProposerPermission_IsForbidden()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve");

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Approvals.CreateAsync(
            new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant", Guid.NewGuid(), "{}", "{}", "x"),
            Maker, Approver, null, default));

        Assert.Equal("approval.proposer_forbidden", ex.Code);
    }

    [Fact]
    public async Task Approve_TwoRequiredApprovals_StaysPendingUntilSecondApprover()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", required: 2, module: "merchant");
        var created = await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "Fraud review"), Maker, Editor, null, default);

        var first = await h.Approvals.ApproveAsync(created.Id, new DecideApprovalRequest("ok", created.RowVersion),
            Checker, Approver, null, null, null, default);
        Assert.Equal("pending", first.Status);
        Assert.Equal(1, first.ApprovedCount);

        var second = await h.Approvals.ApproveAsync(created.Id, new DecideApprovalRequest("ok", first.RowVersion),
            SecondChecker, Approver, null, null, null, default);
        Assert.Equal("approved", second.Status);

        // Owner-dispatched actions still go through the outbox.
        Assert.Equal(1, await h.Db.AdminOutbox.CountAsync(o => o.ApprovalId == created.Id));
    }

    [Fact]
    public async Task Approve_WithoutApproverPermission_IsForbidden()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve");
        var created = await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "x"), Maker, Editor, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Approvals.ApproveAsync(created.Id,
            new DecideApprovalRequest("ok", created.RowVersion), Checker, Editor, null, null, null, default));

        Assert.Equal("approval.approver_permission_missing", ex.Code);
        Assert.Equal(403, ex.StatusCode);
    }

    [Fact]
    public async Task Approve_SameRoleForbiddenPolicy_BlocksApproverWithRequesterRole()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", forbidSameRole: true);
        var created = await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "x"), Maker, Editor, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Approvals.ApproveAsync(created.Id,
            new DecideApprovalRequest("ok", created.RowVersion), Checker, ApproverSameRole, null, null, null, default));

        Assert.Equal("approval.same_role_forbidden", ex.Code);
    }

    [Fact]
    public async Task Approve_FrozenLimitIncrease_SkipsPolicyChecksAndKeepsLegacyPath()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, ApprovalRouting.FrozenLimitIncrease, "merchant.settings.propose", "merchant.settings.approve");
        var merchantId = Guid.NewGuid();
        var approval = new ApprovalRequest
        {
            ActionType = ApprovalRouting.FrozenLimitIncrease, TargetModule = "admin", TargetEntityType = "MerchantSettings",
            TargetEntityId = merchantId, RequestedBy = Maker.UserId, ExpiresAtUtc = DateTime.UtcNow.AddHours(24), Reason = "limit"
        };
        h.Db.ApprovalRequests.Add(approval);
        h.Db.MerchantSettings.Add(new MerchantSettings
        {
            MerchantId = merchantId, FeePlanCode = "standard_merchant", Version = 2, Status = "pending_approval",
            ApprovalRequestId = approval.Id, EffectiveFromUtc = DateTime.UtcNow, UpdatedAtUtc = DateTime.UtcNow
        });
        await h.Db.SaveChangesAsync();

        // An approver with no permissions at all: the frozen flow never checked policies.
        var result = await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", 0),
            Checker, CallerContext.Empty, null, null, null, default);

        Assert.Equal("approved", result.Status);
        Assert.Equal("applied", result.ExecutionState);
        Assert.Equal(1, await h.Db.AdminOutbox.CountAsync(o => o.ApprovalId == approval.Id));
        Assert.Equal("active", (await h.Db.MerchantSettings.SingleAsync()).Status);
    }

    // ── Policy changes ───────────────────────────────────────────────────────

    [Fact]
    public async Task PolicyChange_OnlyAppliesAfterApproval()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "approval.policy.change", "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", module: "merchant");

        var change = await h.Policies.ProposeChangeAsync("merchant.suspend",
            new ProposePolicyChangeRequest("merchants.edit", "merchants.approve", 2, null, 24, false, true, true,
                "Suspensions need dual control", 0), Maker, Editor, null, null, default);

        var unchanged = await h.Policies.GetAsync("merchant.suspend", default);
        Assert.Equal(1, unchanged.RequiredApprovals);
        Assert.Equal(change.Id, unchanged.PendingChangeApprovalId);

        var approved = await h.Approvals.ApproveAsync(change.Id, new DecideApprovalRequest("agreed", change.RowVersion),
            Checker, Approver, null, null, null, default);
        Assert.Equal("applied", approved.ExecutionState);
        Assert.Empty(h.Db.AdminOutbox);

        var updated = await h.Policies.GetAsync("merchant.suspend", default);
        Assert.Equal(2, updated.RequiredApprovals);
        Assert.Equal(24, updated.ExpiryHours);
        Assert.True(updated.ForbiddenSameRole);
        Assert.Equal(Maker.UserId, updated.UpdatedBy);
        Assert.Null(updated.PendingChangeApprovalId);
    }

    [Fact]
    public async Task PolicyChange_FrozenPolicy_IsRejected()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, ApprovalRouting.FrozenLimitIncrease, "a", "b");

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Policies.ProposeChangeAsync(ApprovalRouting.FrozenLimitIncrease,
            new ProposePolicyChangeRequest("a", "b", 2, null, 24, false, false, true, "try to change", 0), Maker, Editor, null, null, default));
        Assert.Equal("approval_policy.frozen", ex.Code);
    }

    // ── Fees ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task FeeVersion_SubmitAndApprove_ActivatesInAdminWithoutOutbox()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (plan, version) = await DraftPlanWithRuleAsync(h);

        var approval = await SubmitAsync(h, version);
        Assert.Equal(FeeStatuses.PendingApproval, (await h.Fees.GetVersionAsync(version.Id, default)).Status);
        Assert.Equal(ApprovalRouting.AdminLocal, approval.ExecutionMode);

        var approved = await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("Looks right", approval.RowVersion),
            Checker, Approver, null, null, null, default);

        Assert.Equal("applied", approved.ExecutionState);
        Assert.Empty(h.Db.AdminOutbox);
        var active = await h.Fees.GetVersionAsync(version.Id, default);
        Assert.Equal(FeeStatuses.Active, active.Status);
        Assert.Equal(Checker.UserId, active.ApprovedBy);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);
        Assert.True(await h.Db.AuditLogs.AnyAsync(a => a.Action == "fee.version.activate" && a.Hash != null));
    }

    // ── Fee plan suspend / reinstate ─────────────────────────────────────────

    private static async Task<FeePlanDto> ActivePlanAsync(Harness h)
    {
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, FeePlanService.SuspendAction, "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, FeePlanService.ReinstateAction, "configuration.edit", "configuration.approve");
        var (plan, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", approval.RowVersion),
            Checker, Approver, null, null, null, default);
        return await h.Fees.GetPlanAsync(plan.Id, default);
    }

    [Fact]
    public async Task FeePlan_SuspendNeedsApproval_ThenReinstateNeedsApproval()
    {
        var h = Create();
        var plan = await ActivePlanAsync(h);
        Assert.Equal(FeeStatuses.Active, plan.Status);

        var suspend = await h.Fees.SuspendPlanAsync(plan.Id, new FeeReasonRequest("Pricing under review"), Maker, Editor, null, default);
        Assert.Equal(FeePlanService.SuspendAction, suspend.ActionType);
        Assert.Equal(ApprovalRouting.AdminLocal, suspend.ExecutionMode);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);

        var applied = await h.Approvals.ApproveAsync(suspend.Id, new DecideApprovalRequest("Agreed", suspend.RowVersion),
            Checker, Approver, null, null, null, default);
        Assert.Equal("applied", applied.ExecutionState);
        Assert.Equal(FeeStatuses.Suspended, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);
        Assert.Empty(h.Db.AdminOutbox);

        var reinstate = await h.Fees.ReinstatePlanAsync(plan.Id, new FeeReasonRequest("Review finished"), Maker, Editor, null, default);
        Assert.Equal(FeeStatuses.Suspended, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);

        await h.Approvals.ApproveAsync(reinstate.Id, new DecideApprovalRequest("Agreed", reinstate.RowVersion),
            Checker, Approver, null, null, null, default);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);
        Assert.True(await h.Db.AuditLogs.AnyAsync(a => a.Action == "fee.plan.suspend"));
        Assert.True(await h.Db.AuditLogs.AnyAsync(a => a.Action == "fee.plan.reinstate"));
    }

    [Fact]
    public async Task FeePlan_SecondPendingStatusChange_IsRejected()
    {
        var h = Create();
        var plan = await ActivePlanAsync(h);
        await h.Fees.SuspendPlanAsync(plan.Id, new FeeReasonRequest("Pricing under review"), Maker, Editor, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Fees.SuspendPlanAsync(plan.Id, new FeeReasonRequest("Again please"), Maker, Editor, null, default));
        Assert.Equal("fee_plan.change_pending", ex.Code);
    }

    [Fact]
    public async Task FeePlan_RejectedSuspension_LeavesPlanActive_AndReinstateNeedsSuspendedPlan()
    {
        var h = Create();
        var plan = await ActivePlanAsync(h);
        var suspend = await h.Fees.SuspendPlanAsync(plan.Id, new FeeReasonRequest("Pricing under review"), Maker, Editor, null, default);

        await h.Approvals.RejectAsync(suspend.Id, new DecideApprovalRequest("Not needed", suspend.RowVersion),
            Checker, Approver, null, default);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetPlanAsync(plan.Id, default)).Status);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Fees.ReinstatePlanAsync(plan.Id, new FeeReasonRequest("Nothing to undo"), Maker, Editor, null, default));
        Assert.Equal("state.invalid_transition", ex.Code);
    }

    // ── Payment approvals requested from the finance screens ─────────────────

    private static CreateApprovalRequest RefundApproval(Guid refundId) =>
        new("refund.approve", "payment", "Refund", refundId, """{"reason":"Customer charged twice"}""", """{"status":"pending"}""",
            "Customer charged twice", "high", 150_000, "ETB");

    private static readonly CallerContext RefundProposer = new(["support"], ["payments.view", "payments.refund"]);

    [Fact]
    public async Task PaymentApproval_SecondPendingRequestForSameRecord_IsRejected()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "refund.approve", "payments.refund", "payments.manage", module: "payment");
        var refundId = Guid.NewGuid();
        await h.Approvals.CreateAsync(RefundApproval(refundId), Maker, RefundProposer, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Approvals.CreateAsync(RefundApproval(refundId), Checker, RefundProposer, null, default));
        Assert.Equal("approval.duplicate_pending", ex.Code);

        // A different refund is unaffected.
        await h.Approvals.CreateAsync(RefundApproval(Guid.NewGuid()), Maker, RefundProposer, null, default);
    }

    [Fact]
    public async Task List_FiltersByTargetEntityIds()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "refund.approve", "payments.refund", "payments.manage", module: "payment");
        var wanted = Guid.NewGuid();
        await h.Approvals.CreateAsync(RefundApproval(wanted), Maker, RefundProposer, null, default);
        await h.Approvals.CreateAsync(RefundApproval(Guid.NewGuid()), Maker, RefundProposer, null, default);

        var page = await h.Approvals.ListAsync(new ApprovalFilter(TargetEntityIds: [wanted]), Maker.UserId, default);

        Assert.Equal(1, page.TotalCount);
        Assert.Equal(wanted, page.Items.Single().TargetEntityId);
    }

    [Fact]
    public async Task FeeVersion_MakerCannotApproveOwnSubmission()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Approvals.ApproveAsync(approval.Id,
            new DecideApprovalRequest("self", approval.RowVersion), Maker, Approver, null, null, null, default));
        Assert.Equal("approval.self_approval_forbidden", ex.Code);
    }

    [Fact]
    public async Task FeeVersion_RequestChanges_ReturnsVersionToDraft()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);

        var result = await h.Approvals.RequestChangesAsync(approval.Id, new DecideApprovalRequest("Card fee too low", approval.RowVersion),
            Checker, Approver, null, default);

        Assert.Equal("changes_requested", result.Status);
        var draft = await h.Fees.GetVersionAsync(version.Id, default);
        Assert.Equal(FeeStatuses.Draft, draft.Status);
        Assert.Null(draft.ApprovalRequestId);

        // Editable again.
        await h.Fees.AddRuleAsync(version.Id, CardRule(name: "Wallet", priority: 50) with { PaymentMethod = "wallet" }, Maker, default);
    }

    [Fact]
    public async Task FeeVersion_ActiveVersionIsImmutable_NewVersionCopiesRules()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (plan, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", approval.RowVersion),
            Checker, Approver, null, null, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Fees.AddRuleAsync(version.Id, CardRule(priority: 10), Maker, default));
        Assert.Equal("fee_version.immutable", ex.Code);

        var v2 = await h.Fees.CreateVersionAsync(plan.Id, new CreateFeePlanVersionRequest(null, "Lower card fee"), Maker, default);
        Assert.Equal(2, v2.VersionNumber);
        Assert.Equal(version.Id, v2.BasedOnVersionId);
        Assert.Single(v2.Rules);
        Assert.NotEqual(version.Rules.Single().Id, v2.Rules.Single().Id);

        await h.Fees.UpdateRuleAsync(v2.Id, v2.Rules.Single().Id, CardRule(bps: 150), Maker, default);
        Assert.Equal(180, (await h.Fees.GetVersionAsync(version.Id, default)).Rules.Single().PercentageBps);

        var diff = await h.Fees.CompareAsync(plan.Id, version.Id, v2.Id, default);
        var row = Assert.Single(diff.Rules);
        Assert.Equal("changed", row.Change);
        Assert.Contains("percentageBps", row.ChangedFields);
    }

    [Fact]
    public async Task FeeRules_ConflictingRulesAreRejected()
    {
        var h = Create();
        var (_, version) = await DraftPlanWithRuleAsync(h);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Fees.AddRuleAsync(version.Id, CardRule(bps: 150, name: "Card duplicate"), Maker, default));
        Assert.Equal("fee_rule.conflict", ex.Code);
    }

    [Fact]
    public async Task FeeRules_InvalidCalculationFieldsAreRejected()
    {
        var h = Create();
        var (_, version) = await DraftPlanWithRuleAsync(h);

        var bad = CardRule(priority: 20) with { CalculationType = "fixed", PercentageBps = 100, FixedAmountMinor = null };
        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Fees.AddRuleAsync(version.Id, bad, Maker, default));
        Assert.Equal("fee_rule.invalid", ex.Code);

        var minMax = CardRule(priority: 30) with { MinFeeMinor = 900, MaxFeeMinor = 100 };
        ex = await Assert.ThrowsAsync<DomainException>(() => h.Fees.AddRuleAsync(version.Id, minMax, Maker, default));
        Assert.Equal("fee_rule.invalid", ex.Code);
    }

    [Fact]
    public async Task FeeVersion_RetireWhenMerchantApiUnavailable_Returns503()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", approval.RowVersion),
            Checker, Approver, null, null, null, default);

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            h.Fees.RetireVersionAsync(version.Id, new FeeReasonRequest("Replaced by V2"), Maker, default));
        Assert.Equal(503, ex.StatusCode);
        Assert.Equal("owner.unavailable", ex.Code);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetVersionAsync(version.Id, default)).Status);
    }

    [Fact]
    public async Task FeeVersion_RetireWhenNoMerchantsAssigned_Succeeds()
    {
        var h = Create(new FixedMerchantOwner("""{"success":true,"data":{"items":[],"totalCount":0}}"""));
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var approval = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", approval.RowVersion),
            Checker, Approver, null, null, null, default);

        var retired = await h.Fees.RetireVersionAsync(version.Id, new FeeReasonRequest("Replaced by V2"), Maker, default);
        Assert.Equal(FeeStatuses.Retired, retired.Status);
    }

    [Fact]
    public async Task FeeVersion_FutureEffectiveDate_IsScheduledThenActivatedByJob()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var effective = DateTime.UtcNow.AddDays(3);
        var approval = await h.Fees.SubmitVersionAsync(version.Id,
            new SubmitFeeVersionRequest("December pricing", effective, version.RowVersion), Maker, Editor, null, default);
        await h.Approvals.ApproveAsync(approval.Id, new DecideApprovalRequest("ok", approval.RowVersion),
            Checker, Approver, null, null, null, default);

        Assert.Equal(FeeStatuses.Scheduled, (await h.Fees.GetVersionAsync(version.Id, default)).Status);

        var changed = await FeeScheduleActivationService.RunOnceAsync(h.Db, new AdminAuditWriter(h.Db), effective.AddMinutes(1), default);
        Assert.Equal(1, changed);
        Assert.Equal(FeeStatuses.Active, (await h.Fees.GetVersionAsync(version.Id, default)).Status);
    }

    [Fact]
    public async Task FeeOverride_ApprovalActivatesAndRejectionMarksRejected()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, MerchantFeeOverrideService.CreateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var activation = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(activation.Id, new DecideApprovalRequest("ok", activation.RowVersion),
            Checker, Approver, null, null, null, default);
        var ruleId = version.Rules.Single().Id;

        var merchantA = Guid.NewGuid();
        var request = await h.Overrides.RequestAsync(new CreateMerchantFeeOverrideRequest(
            merchantA, "Addis Electronics", ruleId, 150, null, null, null, "Negotiated commercial agreement", null, null),
            Maker, Editor, null, default);
        await h.Approvals.ApproveAsync(request.Id, new DecideApprovalRequest("Agreed", request.RowVersion),
            Checker, Approver, null, null, null, default);
        var active = Assert.Single(await h.Overrides.ListAsync(merchantA, null, default));
        Assert.Equal(FeeStatuses.Active, active.Status);
        Assert.Equal(180, active.OriginalPercentageBps);

        var merchantB = Guid.NewGuid();
        var second = await h.Overrides.RequestAsync(new CreateMerchantFeeOverrideRequest(
            merchantB, "Blue Nile", ruleId, 100, null, null, null, "Aggressive discount ask", null, null),
            Maker, Editor, null, default);
        await h.Approvals.RejectAsync(second.Id, new DecideApprovalRequest("Too low", second.RowVersion),
            Checker, Approver, null, default);
        Assert.Equal(FeeStatuses.Rejected, Assert.Single(await h.Overrides.ListAsync(merchantB, null, default)).Status);
    }

    [Fact]
    public async Task Summary_CountsByStatus()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        await SubmitAsync(h, version);

        var summary = await h.Approvals.SummaryAsync(Maker.UserId, default);
        Assert.Equal(1, summary.Pending);
        Assert.Equal(1, summary.MyOpenRequests);
    }

    [Fact]
    public async Task Summary_AwaitingMe_CountsOnlyRequestsTheCallerMayApprove()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", required: 2,
            forbidSameRole: true, module: "merchant");
        var created = await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "Fraud review"), Maker, Editor, null, default);

        Assert.Equal(1, (await h.Approvals.SummaryAsync(Checker.UserId, Approver, default)).AwaitingMe);
        Assert.Equal(0, (await h.Approvals.SummaryAsync(Maker.UserId, Approver, default)).AwaitingMe);       // own request
        Assert.Equal(0, (await h.Approvals.SummaryAsync(Checker.UserId, Editor, default)).AwaitingMe);       // no approver permission
        Assert.Equal(0, (await h.Approvals.SummaryAsync(Checker.UserId, ApproverSameRole, default)).AwaitingMe); // same role as requester

        await h.Approvals.ApproveAsync(created.Id, new DecideApprovalRequest("ok", created.RowVersion),
            Checker, Approver, null, null, null, default);
        Assert.Equal(0, (await h.Approvals.SummaryAsync(Checker.UserId, Approver, default)).AwaitingMe);       // already approved
        Assert.Equal(1, (await h.Approvals.SummaryAsync(SecondChecker.UserId, Approver, default)).AwaitingMe);
    }

    // ── Maker-checker minimum: at least one approver ─────────────────────────

    private static CreateApprovalRequest HoldRequest(Guid payoutId) =>
        new("payout.hold", "payment", "Payout", payoutId, "{\"reason\":\"Suspicious beneficiary\"}", "{}", "Suspicious beneficiary");

    [Fact]
    public async Task StoredZeroPolicy_StillNeedsOneApprover_AndSendsNothingYet()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "payout.hold", "settlement.manage", "settlement.manage", required: 0, module: "payment");

        var dto = await h.Approvals.CreateAsync(HoldRequest(Guid.NewGuid()), Maker, Finance, null, default);

        Assert.Equal("pending", dto.Status);
        Assert.Equal("not_started", dto.ExecutionState);
        Assert.Equal(1, dto.RequiredApprovals);
        Assert.Equal(0, await h.Db.AdminOutbox.CountAsync(o => o.ApprovalId == dto.Id));
    }

    [Fact]
    public async Task StoredZeroPolicy_StillNeedsTheProposerPermission()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "payout.hold", "settlement.manage", "settlement.manage", required: 0, module: "payment");

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Approvals.CreateAsync(HoldRequest(Guid.NewGuid()), Maker, Editor, null, default));
        Assert.Equal("approval.proposer_forbidden", ex.Code);
    }

    [Fact]
    public async Task StoredZeroPolicy_AboveThreshold_NeedsTwoApprovers()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, "refund.approve", "settlement.manage", "settlement.manage", required: 0, module: "payment");
        var policy = await h.Db.ApprovalPolicies.SingleAsync(p => p.ActionType == "refund.approve");
        policy.AmountThresholdMinor = 10_000;
        await h.Db.SaveChangesAsync();

        var small = await h.Approvals.CreateAsync(new CreateApprovalRequest("refund.approve", "payment", "Refund", Guid.NewGuid(),
            "{}", "{}", "Small refund", AmountMinor: 5_000, Currency: "ETB"), Maker, Finance, null, default);
        var large = await h.Approvals.CreateAsync(new CreateApprovalRequest("refund.approve", "payment", "Refund", Guid.NewGuid(),
            "{}", "{}", "Large refund", AmountMinor: 50_000, Currency: "ETB"), Maker, Finance, null, default);

        Assert.Equal("pending", small.Status);
        Assert.Equal(1, small.RequiredApprovals);
        Assert.Equal("pending", large.Status);
        Assert.Equal(2, large.RequiredApprovals);
        Assert.Equal(0, await h.Db.AdminOutbox.CountAsync());
    }

    [Fact]
    public async Task StoredZeroPolicy_OnAnAdminLocalAction_NeedsOneApprover()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve", required: 0);
        var (_, version) = await DraftPlanWithRuleAsync(h);

        var approval = await SubmitAsync(h, version);

        Assert.Equal("pending", approval.Status);
        Assert.Equal(1, approval.RequiredApprovals);
    }

    [Theory]
    [InlineData(ApprovalRouting.PolicyChangeAction, "configuration.edit", "configuration.approve", 0, "approval_policy.min_one_approver")]
    [InlineData("payout.hold", "settlement.manage", "settlement.manage", 0, "approval_policy.min_one_approver")]
    [InlineData("payout.status_inquiry", "settlement.manage", "settlement.manage", 0, "approval_policy.min_one_approver")]
    [InlineData("payout.hold", "settlement manage", "settlement.manage", 1, "approval_policy.invalid_permission")]
    public async Task ProposeChange_RejectsZeroApprovers_AndMalformedCodes(
        string action, string proposer, string approver, int required, string code)
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, action, "configuration.edit", "configuration.approve", module: "admin");

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Policies.ProposeChangeAsync(action,
            new ProposePolicyChangeRequest(proposer, approver, required, null, 24, false, false, true, "Tighten the rules", 0),
            Maker, Editor, null, null, default));

        Assert.Equal(code, ex.Code);
    }

    [Fact]
    public async Task PendingPolicyChangeToZero_FailsOnApproval_AndKeepsThePolicy()
    {
        // A change raised before the maker-checker minimum, still waiting for approval.
        var h = Create();
        await SeedPolicyAsync(h.Db, ApprovalRouting.PolicyChangeAction, "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, "payout.hold", "settlement.manage", "settlement.manage", module: "payment");
        var proposal = new PolicyChangeProposal("payout.hold", 0, "settlement.manage", "settlement.manage", 0, null, 24, false, false, true);
        var staged = await h.Approvals.StageAsync(new CreateApprovalRequest(
            ApprovalRouting.PolicyChangeAction, "admin", "ApprovalPolicy", null,
            JsonSerializer.Serialize(proposal, PolicyChangeProposal.Json), "{}", "Old request for zero approvers"),
            Maker, Editor, null, default);
        await h.Db.SaveChangesAsync();

        var result = await h.Approvals.ApproveAsync(staged.Id, new DecideApprovalRequest("agreed", staged.RowVersion),
            Checker, Approver, null, null, null, default);

        Assert.Equal("failed", result.ExecutionState);
        Assert.Contains("at least 1 approver", result.LastError);
        Assert.Equal(1, (await h.Policies.GetAsync("payout.hold", default)).RequiredApprovals);
    }

    [Fact]
    public async Task Seeder_RaisesZeroApprovalPolicies_IncludingStaffEditedOnes_AndFixesOldWording()
    {
        var db = new AdminDbContext(new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);
        db.ApprovalPolicies.AddRange(
            new ApprovalPolicy
            {
                ActionType = "payout.hold", ProposerPermission = "settlement.manage", ApproverPermission = "settlement.manage",
                RequiredApprovals = 0, ExpiryHours = 24, TargetModule = "payment", IsActive = true,
                Description = "Places a payout on compliance hold in Payment. Runs without a second approver."
            },
            new ApprovalPolicy
            {
                ActionType = "reconciliation.run", ProposerPermission = "settlement.manage", ApproverPermission = "settlement.manage",
                RequiredApprovals = 0, ExpiryHours = 24, TargetModule = "payment", IsActive = true,
                UpdatedBy = Guid.NewGuid(), Description = "Edited by staff"
            });
        await db.SaveChangesAsync();

        await AllTech.Admin.Infrastructure.AdminSeeder.SeedAsync(db);

        Assert.DoesNotContain(await db.ApprovalPolicies.ToListAsync(), p => p.RequiredApprovals < 1);
        var hold = await db.ApprovalPolicies.SingleAsync(p => p.ActionType == "payout.hold");
        Assert.DoesNotContain("without a second approver", hold.Description);
        Assert.Equal("Edited by staff", (await db.ApprovalPolicies.SingleAsync(p => p.ActionType == "reconciliation.run")).Description);
    }

    // ── Dashboard & audit ────────────────────────────────────────────────────

    [Fact]
    public async Task FeeDashboard_CountsPendingAndScheduledWork()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        await h.Fees.SubmitVersionAsync(version.Id,
            new SubmitFeeVersionRequest("December pricing", DateTime.UtcNow.AddDays(2), version.RowVersion), Maker, Editor, null, default);

        var dashboard = await new FeeDashboardService(h.Db).GetAsync(default);
        Assert.Equal(1, dashboard.TotalPlans);
        Assert.Equal(1, dashboard.PendingVersions);
        Assert.Equal(1, dashboard.PendingFeeApprovals);
        Assert.NotEmpty(dashboard.RecentChanges);

        var approval = dashboard.PendingApprovals.Single();
        await h.Approvals.ApproveAsync(approval.ApprovalId, new DecideApprovalRequest("ok", 0), Checker, Approver, null, null, null, default);

        dashboard = await new FeeDashboardService(h.Db).GetAsync(default);
        Assert.Equal(1, dashboard.ScheduledVersions);
        Assert.Equal(0, dashboard.PendingFeeApprovals);
        Assert.Equal("fee_version", Assert.Single(dashboard.Upcoming).Kind);
    }

    [Fact]
    public async Task FeeAudit_IncludesFeeEventsAndFeeApprovalDecisionsOnly()
    {
        var h = Create();
        await SeedPolicyAsync(h.Db, FeePlanService.ActivateAction, "configuration.edit", "configuration.approve");
        await SeedPolicyAsync(h.Db, "merchant.suspend", "merchants.edit", "merchants.approve", module: "merchant");
        var (_, version) = await DraftPlanWithRuleAsync(h);
        var feeApproval = await SubmitAsync(h, version);
        await h.Approvals.ApproveAsync(feeApproval.Id, new DecideApprovalRequest("ok", feeApproval.RowVersion),
            Checker, Approver, null, null, null, default);

        // An unrelated approval must not appear in the fee audit.
        await h.Approvals.CreateAsync(new CreateApprovalRequest("merchant.suspend", "merchant", "Merchant",
            Guid.NewGuid(), "{}", "{}", "unrelated"), Maker, Editor, null, default);

        var service = new FeeDashboardService(h.Db);
        var all = await service.AuditAsync(new FeeAuditFilter(), default);
        Assert.Contains(all.Items, a => a.Action == "fee.plan.create");
        Assert.Contains(all.Items, a => a.Action == "fee.version.activate");
        Assert.Contains(all.Items, a => a.Action == "approval.request.approve" && a.ApprovalId == feeApproval.Id);
        Assert.DoesNotContain(all.Items, a => a.ReasonText == "unrelated");

        var forVersion = await service.AuditAsync(new FeeAuditFilter(EntityIds: [version.Id.ToString()]), default);
        Assert.All(forVersion.Items, a => Assert.Equal(version.Id.ToString(), a.EntityId));
        Assert.Contains(forVersion.Items, a => a.Action == "fee.version.submit");
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    /// <summary>Identity is not under test here: report that enough approvers exist.</summary>
    private sealed class EnoughApprovers : IApproverCapacityService
    {
        public Task<ApproverCapacityDto> CheckAsync(string proposerPermission, string approverPermission, int requiredApprovals,
            bool forbiddenSameRole, long? amountThresholdMinor, string? authorizationHeader, CancellationToken ct)
            => Task.FromResult(new ApproverCapacityDto(ApproverCapacityDto.Ok, 1, requiredApprovals + 1, requiredApprovals,
                requiredApprovals, Array.Empty<string>()));
    }

    private sealed class NoMerchantApi : IMerchantApiClient
    {
        public Task<HttpResponseMessage> ForwardAsync(HttpRequest incomingRequest, string targetRelativePath, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Merchant API not available in tests.");

        public Task<HttpResponseMessage> PostAsync(string targetRelativePath, string jsonBody, string? authorizationHeader, string? correlationId, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Merchant API not available in tests.");
    }

    private class UnavailableMerchantOwner : IMerchantOwnerClient
    {
        public Task<OwnerReadResult<JsonElement>> GetMerchantCountsAsync(CancellationToken ct = default) => Task.FromResult(OwnerReadResult<JsonElement>.Unavailable());
        public virtual Task<OwnerReadResult<JsonElement>> GetFeeAssignmentsAsync(string queryString, CancellationToken ct = default) => Task.FromResult(OwnerReadResult<JsonElement>.Unavailable());
        public Task<OwnerReadResult<JsonElement>> GetMerchantFeeAssignmentAsync(Guid merchantId, CancellationToken ct = default) => Task.FromResult(OwnerReadResult<JsonElement>.Unavailable());
    }

    private sealed class FixedMerchantOwner(string json) : UnavailableMerchantOwner
    {
        public override Task<OwnerReadResult<JsonElement>> GetFeeAssignmentsAsync(string queryString, CancellationToken ct = default)
            => Task.FromResult(OwnerReadResult<JsonElement>.Ok(JsonDocument.Parse(json).RootElement.Clone()));
    }
}
