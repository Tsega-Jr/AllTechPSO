using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Approvals.Services;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.Risk;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

/// <summary>
/// Risk rules live in Payment; Admin raises approvals that the outbox delivers to
/// /internal/v1/risk/rules. Proposals are refused until Payment's commands are enabled.
/// </summary>
public class AdminRiskRuleApprovalTests
{
    private static readonly Actor Maker = new(Guid.NewGuid(), "risk.maker@alltech.et");
    private static readonly Actor Checker = new(Guid.NewGuid(), "risk.checker@alltech.et");
    private static readonly CallerContext PaymentsManager = new(["risk_ops"], ["payments.view", "payments.manage"]);
    private static readonly CallerContext PaymentsViewer = new(["support"], ["payments.view"]);

    private const string BlocklistRule =
        """{"name":"Block proxy","ruleType":"blocklist","action":"decline","priority":10,"merchantId":null,"conditions":{"subject":"ip","values":["10.0.0.99","2001:db8::1"]},"reason":"Fraud ring"}""";
    private const string VelocityRule =
        """{"name":"Phone burst","ruleType":"velocity","action":"review","priority":50,"conditions":{"subject":"phone","maxAttempts":5,"windowSeconds":600}}""";
    private const string AmountRule =
        """{"name":"High value","ruleType":"amount_limit","action":"review","priority":100,"merchantId":"7d9f2a7e-2f0b-4c55-9d6b-6a1b0c3f0e11","conditions":{"maxAmount":50000000,"currency":"ETB"}}""";

    // ── Routing ──────────────────────────────────────────────────────────────

    [Fact]
    public void RiskActions_RouteToPaymentInternalEndpoints()
    {
        var id = Guid.NewGuid();
        Assert.Equal("/internal/v1/risk/rules", ApprovalRouting.BuildEndpoint("risk.rule.create", "payment", null));
        Assert.Equal($"/internal/v1/risk/rules/{id}/update", ApprovalRouting.BuildEndpoint("risk.rule.update", "payment", id));
        Assert.Equal($"/internal/v1/risk/rules/{id}/status", ApprovalRouting.BuildEndpoint("risk.rule.status_change", "payment", id));
        Assert.Equal(ApprovalRouting.OwnerDispatch, ApprovalRouting.Mode("risk.rule.create", handledLocally: false));
    }

    // ── Proposal shape ───────────────────────────────────────────────────────

    [Theory]
    [InlineData(BlocklistRule)]
    [InlineData(VelocityRule)]
    [InlineData(AmountRule)]
    public void Validator_AcceptsEachRuleType(string proposal)
    {
        PaymentProposalValidator.Validate("risk.rule.create", null, proposal);
        PaymentProposalValidator.Validate("risk.rule.update", Guid.NewGuid(), proposal);
    }

    [Theory]
    [InlineData("""{"ruleType":"blocklist","action":"decline","priority":10,"conditions":{"subject":"ip","values":["1.2.3.4"]}}""", "name")]
    [InlineData("""{"name":"x","ruleType":"geo","action":"decline","priority":10,"conditions":{}}""", "ruleType")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"approve","priority":10,"conditions":{"subject":"ip","values":["1.2.3.4"]}}""", "action")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":0,"conditions":{"subject":"ip","values":["1.2.3.4"]}}""", "priority")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":10,"merchantId":"nope","conditions":{"subject":"ip","values":["1.2.3.4"]}}""", "merchantId")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":10}""", "conditions")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":10,"conditions":{"subject":"ip","values":[]}}""", "conditions.values")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":10,"conditions":{"subject":"ip","values":["not-an-ip"]}}""", "IP")]
    [InlineData("""{"name":"x","ruleType":"blocklist","action":"decline","priority":10,"conditions":{"subject":"merchant","values":["a"]}}""", "conditions.subject")]
    [InlineData("""{"name":"x","ruleType":"velocity","action":"review","priority":10,"conditions":{"subject":"ip","maxAttempts":5,"windowSeconds":10}}""", "windowSeconds")]
    [InlineData("""{"name":"x","ruleType":"velocity","action":"review","priority":10,"conditions":{"subject":"ip","maxAttempts":0,"windowSeconds":600}}""", "maxAttempts")]
    [InlineData("""{"name":"x","ruleType":"amount_limit","action":"review","priority":10,"conditions":{"maxAmount":-1,"currency":"ETB"}}""", "maxAmount")]
    [InlineData("""{"name":"x","ruleType":"amount_limit","action":"review","priority":10,"conditions":{"maxAmount":100,"currency":"BIRR"}}""", "currency")]
    public void Validator_RejectsBadProposals(string proposal, string mentions)
    {
        var ex = Assert.Throws<DomainException>(() => PaymentProposalValidator.Validate("risk.rule.create", null, proposal));
        Assert.Equal("approval.proposal_invalid", ex.Code);
        Assert.Contains(mentions, ex.Message);
    }

    [Theory]
    [InlineData("risk.rule.update")]
    [InlineData("risk.rule.status_change")]
    public void Validator_ChangesNeedTheRuleId(string action)
    {
        var body = action == "risk.rule.update" ? VelocityRule : """{"status":"disabled"}""";
        var ex = Assert.Throws<DomainException>(() => PaymentProposalValidator.Validate(action, null, body));
        Assert.Contains("targetEntityId", ex.Message);
    }

    [Fact]
    public void Validator_StatusChange_NeedsActiveOrDisabled()
    {
        PaymentProposalValidator.Validate("risk.rule.status_change", Guid.NewGuid(), """{"status":"active","reason":"x"}""");
        PaymentProposalValidator.Validate("risk.rule.status_change", Guid.NewGuid(), """{"status":"disabled"}""");
        Assert.Throws<DomainException>(() =>
            PaymentProposalValidator.Validate("risk.rule.status_change", Guid.NewGuid(), """{"status":"draft"}"""));
    }

    // ── Gate and policy ──────────────────────────────────────────────────────

    [Fact]
    public async Task Create_WhilePaymentCommandsDisabled_IsRefused()
    {
        var (db, approvals) = await CreateAsync(enabled: false);

        var ex = await Assert.ThrowsAsync<DomainException>(() => approvals.CreateAsync(
            Proposal("risk.rule.create", null, BlocklistRule), Maker, PaymentsManager, null, default));

        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("risk.owner_not_ready", ex.Code);
        Assert.Empty(db.ApprovalRequests);
    }

    [Fact]
    public async Task Create_WithoutOptions_IsRefused()
    {
        var db = NewDb();
        var approvals = new ApprovalService(db, new NoMerchantApi(), Array.Empty<IApprovalEffectApplier>(), new AdminAuditWriter(db));

        var ex = await Assert.ThrowsAsync<DomainException>(() => approvals.CreateAsync(
            Proposal("risk.rule.create", null, BlocklistRule), Maker, PaymentsManager, null, default));
        Assert.Equal("risk.owner_not_ready", ex.Code);
    }

    [Fact]
    public async Task Create_WhenEnabled_StagesPendingRequestForOneApprover()
    {
        var (_, approvals) = await CreateAsync(enabled: true);

        var dto = await approvals.CreateAsync(Proposal("risk.rule.create", null, BlocklistRule), Maker, PaymentsManager, null, default);

        Assert.Equal("pending", dto.Status);
        Assert.Equal(1, dto.RequiredApprovals);
        Assert.Equal("not_started", dto.ExecutionState);
        Assert.Equal(ApprovalRouting.OwnerDispatch, dto.ExecutionMode);
        Assert.Equal("/internal/v1/risk/rules", dto.DispatchEndpoint);
    }

    [Fact]
    public async Task Create_WithoutPaymentsManage_IsForbidden()
    {
        var (_, approvals) = await CreateAsync(enabled: true);

        var ex = await Assert.ThrowsAsync<DomainException>(() => approvals.CreateAsync(
            Proposal("risk.rule.create", null, BlocklistRule), Maker, PaymentsViewer, null, default));
        Assert.Equal("approval.proposer_forbidden", ex.Code);
    }

    [Fact]
    public async Task SecondOpenChangeOnSameRule_IsRefused()
    {
        var (_, approvals) = await CreateAsync(enabled: true);
        var ruleId = Guid.NewGuid();

        await approvals.CreateAsync(Proposal("risk.rule.status_change", ruleId, """{"status":"disabled"}"""), Maker, PaymentsManager, null, default);
        var ex = await Assert.ThrowsAsync<DomainException>(() => approvals.CreateAsync(
            Proposal("risk.rule.status_change", ruleId, """{"status":"disabled"}"""), Maker, PaymentsManager, null, default));
        Assert.Equal("approval.duplicate_pending", ex.Code);
    }

    [Fact]
    public async Task Approve_QueuesDeliveryToPayment()
    {
        var (db, approvals) = await CreateAsync(enabled: true);
        var ruleId = Guid.NewGuid();
        var created = await approvals.CreateAsync(Proposal("risk.rule.update", ruleId, VelocityRule), Maker, PaymentsManager, null, default);

        var approved = await approvals.ApproveAsync(created.Id, new DecideApprovalRequest("Looks right", created.RowVersion),
            Checker, PaymentsManager, null, null, null, default);

        Assert.Equal("approved", approved.Status);
        var outbox = Assert.Single(db.AdminOutbox);
        Assert.Equal($"/internal/v1/risk/rules/{ruleId}/update", outbox.Endpoint);
        Assert.Equal("payment", outbox.TargetModule);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static CreateApprovalRequest Proposal(string action, Guid? ruleId, string body) =>
        new(action, "payment", "RiskRule", ruleId, body, "{}", "Fraud ring seen on checkout", "high");

    private static AdminDbContext NewDb() => new(new DbContextOptionsBuilder<AdminDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString())
        .Options);

    private static async Task<(AdminDbContext Db, ApprovalService Approvals)> CreateAsync(bool enabled)
    {
        var db = NewDb();
        foreach (var action in new[] { "risk.rule.create", "risk.rule.update", "risk.rule.status_change" })
        {
            db.ApprovalPolicies.Add(new ApprovalPolicy
            {
                ActionType = action, DisplayName = action, TargetModule = "payment",
                ProposerPermission = "payments.manage", ApproverPermission = "payments.manage",
                RequiredApprovals = 1, ExpiryHours = 72, IsActive = true
            });
        }
        await db.SaveChangesAsync();

        var approvals = new ApprovalService(db, new NoMerchantApi(), Array.Empty<IApprovalEffectApplier>(),
            new AdminAuditWriter(db), new RiskRuleOptions { PaymentCommandsEnabled = enabled });
        return (db, approvals);
    }

    private sealed class NoMerchantApi : IMerchantApiClient
    {
        public Task<HttpResponseMessage> ForwardAsync(HttpRequest incomingRequest, string targetRelativePath, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Merchant API not available in tests.");

        public Task<HttpResponseMessage> PostAsync(string targetRelativePath, string jsonBody, string? authorizationHeader, string? correlationId, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("Merchant API not available in tests.");
    }
}
