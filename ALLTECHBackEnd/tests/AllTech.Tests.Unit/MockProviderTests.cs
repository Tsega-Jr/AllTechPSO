using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.MockProvider;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;
using Xunit;

namespace AllTech.Tests.Unit;

internal sealed class FakeEnvironmentContext : IEnvironmentContext
{
    public FakeEnvironmentContext(bool isSandbox) => IsSandbox = isSandbox;

    public bool IsSandbox { get; }

    public AppEnvironment Current => default;

    public string MerchantSchema => "merchant";

    public string PaymentSchema => "payment";
}

/// <summary>Scripts outcomes per call so tests can drive arbitrary sequences.</summary>
internal sealed class ScriptedOutcomePolicy : IMockOutcomePolicy
{
    private readonly Queue<MockOutcome> _createOutcomes = new();
    private readonly Queue<MockOutcome> _queryOutcomes = new();

    public ScriptedOutcomePolicy OnCreate(params MockOutcome[] outcomes)
    {
        foreach (var outcome in outcomes) _createOutcomes.Enqueue(outcome);
        return this;
    }

    public ScriptedOutcomePolicy OnQuery(params MockOutcome[] outcomes)
    {
        foreach (var outcome in outcomes) _queryOutcomes.Enqueue(outcome);
        return this;
    }

    public MockOutcome ForCreate(CreatePaymentRequestDto request) =>
        _createOutcomes.Count > 0 ? _createOutcomes.Dequeue() : MockOutcome.Succeed;

    public MockOutcome ForQuery(string providerReference) =>
        _queryOutcomes.Count > 0 ? _queryOutcomes.Dequeue() : MockOutcome.Succeed;
}

/// <summary>
/// Contract tests for the developer mock provider (PAY-02-T08 increment 1).
/// The mock's job is to make every provider behaviour — including the failure
/// modes real adapters must survive — testable without credentials.
/// </summary>
public class MockProviderTests
{
    private static readonly IEnvironmentContext Sandbox = new FakeEnvironmentContext(isSandbox: true);
    private static readonly IEnvironmentContext Production = new FakeEnvironmentContext(isSandbox: false);

    private static CreatePaymentRequestDto Request(
        string reference = "ATT-20261019-001",
        long amountMinorUnits = 25000) => new()
        {
            AmountMinorUnits = amountMinorUnits,
            Currency = "ETB",
            PaymentReference = reference,
            AppId = "AllTech-core",
            NotifyUrl = "/api/v1/payments/webhooks/MOCK",
            ReturnUrl = "https://merchant.test/return",
            MerchantName = "Test Merchant"
        };

    private static MockProviderAdapter CreateAdapter(
        IMockOutcomePolicy policy,
        MockProviderOptions? options = null,
        IEnvironmentContext? environment = null) =>
        new(policy, options ?? new MockProviderOptions(), NullLogger<MockProviderAdapter>.Instance, environment);

    [Fact]
    public async Task Create_With_Succeed_Outcome_Returns_Reference_And_Accepts()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.Succeed), environment: Sandbox);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.True(result.Success);
        Assert.Equal("MOCK-ATT-20261019-001", result.ProviderReference);
        Assert.Null(result.ErrorCode);
    }

    [Fact]
    public async Task Create_With_Pending_Outcome_Is_Accepted_Like_A_Wallet_Push()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.Pending), environment: Sandbox);

        var result = await adapter.CreatePaymentAsync(Request());

        // Accepted — the payment is in flight, completion arrives via webhook or query.
        Assert.True(result.Success);
        Assert.StartsWith("MOCK-", result.ProviderReference);
    }

    [Fact]
    public async Task Create_With_Fail_Outcome_Reports_Decline_Without_Fabricating_Success()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.Fail), environment: Sandbox);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("provider.declined", result.ErrorCode);
    }

    [Fact]
    public async Task Create_With_ServerError_Outcome_Reports_Provider_Error()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.ServerError), environment: Sandbox);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("provider.server_error", result.ErrorCode);
    }

    [Fact]
    public async Task Create_With_Timeout_Outcome_Throws_Like_A_Real_HttpClient_Timeout()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.Timeout), environment: Sandbox);

        // The mock simulates the observable behaviour of a real timeout:
        // a cancelled request, not a fake success.
        await Assert.ThrowsAsync<TaskCanceledException>(() => adapter.CreatePaymentAsync(Request()));
    }

    [Fact]
    public async Task Create_Rejects_Zero_Amount_With_The_Same_Guard_As_Real_Adapters()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);

        var result = await adapter.CreatePaymentAsync(Request(amountMinorUnits: 0));

        Assert.False(result.Success);
        Assert.Equal("payment.invalid_amount", result.ErrorCode);
    }

    [Fact]
    public async Task Query_Follows_The_Scripted_Pending_Then_Paid_Sequence()
    {
        var adapter = CreateAdapter(
            new ScriptedOutcomePolicy().OnQuery(MockOutcome.Pending, MockOutcome.Pending, MockOutcome.Succeed),
            environment: Sandbox);

        var first = await adapter.QueryPaymentAsync("MOCK-ATT-1");
        var second = await adapter.QueryPaymentAsync("MOCK-ATT-1");
        var third = await adapter.QueryPaymentAsync("MOCK-ATT-1");

        Assert.False(first.IsPaid);
        Assert.Equal("PENDING", first.RawStatus);
        Assert.False(second.IsPaid);
        Assert.True(third.IsPaid);
        Assert.Equal("COMPLETED", third.RawStatus);
    }

    [Fact]
    public async Task Default_Policy_Flips_To_Paid_After_PendingQueryCount()
    {
        var policy = new MockOutcomePolicy(new MockProviderOptions
        {
            DefaultOutcome = MockOutcome.Pending,
            PendingQueryCount = 2
        });
        var adapter = CreateAdapter(policy, environment: Sandbox);

        Assert.False((await adapter.QueryPaymentAsync("MOCK-ATT-1")).IsPaid);
        Assert.False((await adapter.QueryPaymentAsync("MOCK-ATT-1")).IsPaid);
        Assert.True((await adapter.QueryPaymentAsync("MOCK-ATT-1")).IsPaid);
    }

    [Fact]
    public async Task Mock_Refuses_To_Simulate_Outside_Sandbox()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnCreate(MockOutcome.Succeed), environment: Production);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("mock.disabled_outside_sandbox", result.ErrorCode);
    }

    [Fact]
    public async Task Mock_Refuses_To_Report_Paid_Outside_Sandbox()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy().OnQuery(MockOutcome.Succeed), environment: Production);

        var status = await adapter.QueryPaymentAsync("MOCK-ATT-1");

        Assert.False(status.IsPaid);
        Assert.Equal("MOCK_DISABLED", status.RawStatus);
    }

    [Fact]
    public async Task ParseWebhook_Extracts_The_Same_Fields_As_Real_Provider_Webhooks()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);
        var raw = "{\"tradeStatus\":\"COMPLETED\",\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"MOCK-98765\",\"totalAmount\":150.50}";

        var evt = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());

        Assert.Equal("COMPLETED", evt.TradeStatus);
        Assert.Equal("ATT-12345", evt.OutOrderNo);
        Assert.Equal("MOCK-98765", evt.ProviderReference);
        Assert.Equal(15050, evt.AmountMinorUnits);
    }

    [Fact]
    public async Task ParseWebhook_Never_Assumes_Paid_For_A_Missing_Status()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);
        var raw = "{\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"MOCK-98765\",\"totalAmount\":150.50}";

        var evt = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());

        Assert.Equal("UNKNOWN", evt.TradeStatus);
    }

    [Fact]
    public async Task ParseWebhook_Malformed_Body_Yields_UNKNOWN_Not_A_Payment()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);

        var evt = await adapter.ParseWebhookAsync("not-json", new HeaderDictionary());

        Assert.Equal("UNKNOWN", evt.TradeStatus);
    }

    [Fact]
    public async Task ParseWebhook_Is_Idempotent_For_Duplicate_Callbacks()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);
        var raw = "{\"tradeStatus\":\"COMPLETED\",\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"MOCK-98765\",\"totalAmount\":150.50}";

        var first = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());
        var second = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());

        // Duplicate provider callbacks must produce identical events so
        // downstream deduplication has a stable identity to key on.
        Assert.Equal(first.TradeStatus, second.TradeStatus);
        Assert.Equal(first.OutOrderNo, second.OutOrderNo);
        Assert.Equal(first.ProviderReference, second.ProviderReference);
        Assert.Equal(first.AmountMinorUnits, second.AmountMinorUnits);
    }

    [Fact]
    public void Adapter_Exposes_The_Mock_Provider_Code_That_The_Resolver_Matches()
    {
        var adapter = CreateAdapter(new ScriptedOutcomePolicy(), environment: Sandbox);

        Assert.Equal("MOCK", adapter.ProviderCode);
    }
}
