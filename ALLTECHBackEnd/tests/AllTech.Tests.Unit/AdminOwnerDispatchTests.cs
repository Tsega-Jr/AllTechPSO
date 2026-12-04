using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Admin.Implementation.Approvals.Services;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

/// <summary>
/// Admin → Payment delivery of approved actions: service key, actor, body idempotency
/// fields, retry classification and proposal shape checks.
/// </summary>
public class AdminOwnerDispatchTests
{
    // ── OwnerPayload ─────────────────────────────────────────────────────────

    [Fact]
    public void OwnerPayload_EmptyProposal_GetsIdempotencyFields()
    {
        var approvalId = Guid.NewGuid();
        using var doc = JsonDocument.Parse(OwnerPayload.WithIdempotency("{}", approvalId.ToString(), approvalId));

        Assert.Equal(approvalId.ToString(), doc.RootElement.GetProperty("idempotencyKey").GetString());
        Assert.Equal(approvalId.ToString(), doc.RootElement.GetProperty("approvalReference").GetString());
    }

    [Fact]
    public void OwnerPayload_OverridesProposerSuppliedValuesInAnyCasing_AndKeepsOtherFields()
    {
        var approvalId = Guid.NewGuid();
        var json = OwnerPayload.WithIdempotency(
            """{"reason":"dup charge","IdempotencyKey":"typed","approval_reference":"x","idempotency_key":"y"}""",
            approvalId.ToString(), approvalId);

        using var doc = JsonDocument.Parse(json);
        var names = doc.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        Assert.Equal(["reason", "idempotencyKey", "approvalReference"], names);
        Assert.Equal("dup charge", doc.RootElement.GetProperty("reason").GetString());
        Assert.Equal(approvalId.ToString(), doc.RootElement.GetProperty("idempotencyKey").GetString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    [InlineData("not json")]
    public void OwnerPayload_NonObjectProposal_StartsFromEmptyObject(string? proposal)
    {
        var approvalId = Guid.NewGuid();
        using var doc = JsonDocument.Parse(OwnerPayload.WithIdempotency(proposal, "k", approvalId));
        Assert.Equal("k", doc.RootElement.GetProperty("idempotencyKey").GetString());
    }

    // ── Proposal shape checks ────────────────────────────────────────────────

    [Fact]
    public void ProposalValidator_LedgerAdjustmentMissingFields_IsRejected()
    {
        var ex = Assert.Throws<DomainException>(() =>
            PaymentProposalValidator.Validate("ledger.adjustment.post", null, """{"amount":0}"""));
        Assert.Equal("approval.proposal_invalid", ex.Code);
        Assert.Contains("debitAccountId", ex.Message);
        Assert.Contains("reason", ex.Message);
    }

    [Fact]
    public void ProposalValidator_ValidLedgerAdjustment_Passes()
    {
        PaymentProposalValidator.Validate("ledger.adjustment.post", null,
            $$"""{"DebitAccountId":"{{Guid.NewGuid()}}","creditAccountId":"{{Guid.NewGuid()}}","amount":1500,"currency":"ETB","reason":"Fix"}""");
    }

    [Theory]
    [InlineData("refund.approve")]
    [InlineData("settlement.approve")]
    [InlineData("routing.rule.publish")]
    public void ProposalValidator_TargetedPaymentAction_NeedsTarget(string action)
    {
        var ex = Assert.Throws<DomainException>(() => PaymentProposalValidator.Validate(action, null, "{}"));
        Assert.Equal("approval.proposal_invalid", ex.Code);
        PaymentProposalValidator.Validate(action, Guid.NewGuid(), "{}");
    }

    [Fact]
    public void ProposalValidator_ProviderAvailability_NeedsStatus()
    {
        Assert.Throws<DomainException>(() =>
            PaymentProposalValidator.Validate("provider.availability.change", Guid.NewGuid(), "{}"));
        PaymentProposalValidator.Validate("provider.availability.change", Guid.NewGuid(), """{"status":"disabled"}""");
    }

    [Theory]
    [InlineData("payout.hold", "hold")]
    [InlineData("payout.release", "release")]
    [InlineData("payout.retry", "retry")]
    public void PayoutActions_RouteToPaymentInternalEndpoints_AndNeedTarget(string action, string verb)
    {
        var id = Guid.NewGuid();
        Assert.Equal($"/internal/v1/payouts/{id}/{verb}", ApprovalRouting.BuildEndpoint(action, "payment", id));
        Assert.Equal(ApprovalRouting.OwnerDispatch, ApprovalRouting.Mode(action, handledLocally: false));
        Assert.Throws<DomainException>(() => PaymentProposalValidator.Validate(action, null, """{"reason":"x"}"""));
    }

    [Theory]
    [InlineData("payout.status_inquiry", "/internal/v1/payouts/{0}/status-inquiry")]
    [InlineData("settlement.recalculate", "/internal/v1/settlements/{0}/recalculate")]
    [InlineData("financial_exception.resolve", "/internal/v1/financial-exceptions/{0}/resolve")]
    public void TargetedFinanceActions_RouteToPaymentInternalEndpoints_AndNeedTarget(string action, string template)
    {
        var id = Guid.NewGuid();
        Assert.Equal(string.Format(template, id), ApprovalRouting.BuildEndpoint(action, "payment", id));
        Assert.Equal(ApprovalRouting.OwnerDispatch, ApprovalRouting.Mode(action, handledLocally: false));
        Assert.Throws<DomainException>(() => PaymentProposalValidator.Validate(action, null, """{"reason":"x"}"""));
    }

    [Fact]
    public void ReconciliationRun_RoutesToRunsEndpoint_WithoutTarget()
    {
        Assert.Equal("/internal/v1/reconciliation/runs", ApprovalRouting.BuildEndpoint("reconciliation.run", "payment", null));
        PaymentProposalValidator.Validate("reconciliation.run", null, """{"currency":"ETB","reason":"Daily run"}""");
    }

    [Fact]
    public void ProposalValidator_IgnoresNonPaymentActions()
        => PaymentProposalValidator.Validate("merchant.suspend", null, "garbage");

    // ── Dispatcher ───────────────────────────────────────────────────────────

    private sealed class CapturingHandler(HttpStatusCode status, string body = """{"success":true}""") : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            return new HttpResponseMessage(status) { Content = new StringContent(body) };
        }
    }

    private sealed class TestEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Production;
        public string ApplicationName { get; set; } = "tests";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static (ServiceProvider Sp, OutboxDispatcherService Dispatcher) Build(HttpMessageHandler terminal, string? key = "test-key")
    {
        var dbName = Guid.NewGuid().ToString();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Internal:ApiKey"] = key })
            .Build());
        services.AddSingleton<IHostEnvironment>(new TestEnv());
        services.AddDbContext<AdminDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddTransient<InternalKeyHandler>();
        services.AddHttpClient("owner-payment", c => c.BaseAddress = new Uri("http://payment.test/"))
            .AddHttpMessageHandler<InternalKeyHandler>()
            .ConfigurePrimaryHttpMessageHandler(() => terminal);

        var sp = services.BuildServiceProvider();
        var dispatcher = new OutboxDispatcherService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            sp.GetRequiredService<IHttpClientFactory>(),
            NullLogger<OutboxDispatcherService>.Instance);
        return (sp, dispatcher);
    }

    private static async Task<(Guid ApprovalId, Guid Approver)> SeedApprovedRefundAsync(ServiceProvider sp, string proposal)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
        var approver = Guid.NewGuid();
        var refundId = Guid.NewGuid();
        var approval = new ApprovalRequest
        {
            ActionType = "refund.approve", TargetModule = "payment", TargetEntityType = "Refund",
            TargetEntityId = refundId, ProposalJson = proposal, CurrentJson = "{}", Reason = "Customer refund",
            RiskLevel = "low", Priority = "low", RequestedBy = Guid.NewGuid(), RequestedAtUtc = DateTime.UtcNow,
            Status = "approved", ExpiresAtUtc = DateTime.UtcNow.AddHours(24), RequiredApprovals = 1,
            ExecutionState = "applying"
        };
        db.ApprovalRequests.Add(approval);
        db.ApprovalDecisions.Add(new ApprovalDecision
        {
            ApprovalId = approval.Id, DecidedBy = approver, Decision = "approved", DecidedAtUtc = DateTime.UtcNow
        });
        db.AdminOutbox.Add(new AdminOutbox
        {
            ApprovalId = approval.Id, TargetModule = "payment",
            Endpoint = ApprovalRouting.BuildEndpoint("refund.approve", "payment", refundId),
            PayloadJson = proposal, IdempotencyKey = approval.Id.ToString(), Status = "pending",
            NextAttemptAtUtc = DateTime.UtcNow.AddSeconds(-1)
        });
        await db.SaveChangesAsync();
        return (approval.Id, approver);
    }

    private static async Task<(ApprovalRequest Approval, AdminOutbox Row)> ReadAsync(ServiceProvider sp, Guid approvalId)
    {
        using var scope = sp.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
        return (await db.ApprovalRequests.AsNoTracking().SingleAsync(a => a.Id == approvalId),
                await db.AdminOutbox.AsNoTracking().SingleAsync(o => o.ApprovalId == approvalId));
    }

    [Fact]
    public async Task Dispatch_SendsInternalKeyActorAndBodyIdempotency_AndMarksApplied()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK);
        var (sp, dispatcher) = Build(handler);
        var (approvalId, approver) = await SeedApprovedRefundAsync(sp, """{"reason":"dup charge","idempotencyKey":"spoofed"}""");

        await dispatcher.ProcessBatchAsync(default);

        var req = handler.Request!;
        Assert.Equal("test-key", req.Headers.GetValues("X-Internal-Key").Single());
        Assert.Equal(approver.ToString(), req.Headers.GetValues("X-Actor").Single());
        Assert.Equal(approvalId.ToString(), req.Headers.GetValues("Idempotency-Key").Single());
        Assert.Matches("^/internal/v1/refunds/[0-9a-f-]{36}/approve$", req.RequestUri!.AbsolutePath);

        using var body = JsonDocument.Parse(handler.Body!);
        Assert.Equal(approvalId.ToString(), body.RootElement.GetProperty("idempotencyKey").GetString());
        Assert.Equal(approvalId.ToString(), body.RootElement.GetProperty("approvalReference").GetString());
        Assert.Equal("dup charge", body.RootElement.GetProperty("reason").GetString());

        var (approval, row) = await ReadAsync(sp, approvalId);
        Assert.Equal("applied", approval.ExecutionState);
        Assert.Equal("delivered", row.Status);
    }

    [Fact]
    public async Task Dispatch_Unauthorized_IsRetriedNotRejected()
    {
        var (sp, dispatcher) = Build(new CapturingHandler(HttpStatusCode.Unauthorized, """{"error":"internal_key.invalid"}"""));
        var (approvalId, _) = await SeedApprovedRefundAsync(sp, "{}");

        await dispatcher.ProcessBatchAsync(default);

        var (approval, row) = await ReadAsync(sp, approvalId);
        Assert.Equal("pending", row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.Equal("applying", approval.ExecutionState);
        Assert.Contains("401", row.LastError);
    }

    [Fact]
    public async Task Dispatch_BusinessConflict_IsRejectedByOwner()
    {
        var (sp, dispatcher) = Build(new CapturingHandler(HttpStatusCode.Conflict, """{"error":"refund.not_pending"}"""));
        var (approvalId, _) = await SeedApprovedRefundAsync(sp, "{}");

        await dispatcher.ProcessBatchAsync(default);

        var (approval, row) = await ReadAsync(sp, approvalId);
        Assert.Equal("dead", row.Status);
        Assert.Equal("rejected_by_owner", approval.ExecutionState);
    }

    [Fact]
    public async Task Dispatch_NoKeyConfiguredOutsideDevelopment_SendsNoKeyHeader()
    {
        var handler = new CapturingHandler(HttpStatusCode.OK);
        var (sp, dispatcher) = Build(handler, key: null);
        Environment.SetEnvironmentVariable("AllTech_INTERNAL_API_KEY", null);
        await SeedApprovedRefundAsync(sp, "{}");

        await dispatcher.ProcessBatchAsync(default);

        Assert.False(handler.Request!.Headers.Contains("X-Internal-Key"));
    }
}
