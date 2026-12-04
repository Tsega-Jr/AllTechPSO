using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Providers.Telebirr;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Tests.Unit;

/// <summary>
/// The provider callback endpoint is anonymous. These tests pin that a forged or unconfirmed
/// callback can never mark a live payment as paid (or fail a paid one).
/// </summary>
public class ProviderCallbackPolicyTests
{
    private const long Due = 50_000;

    [Theory]
    [InlineData(CallbackAuthenticity.Rejected, WebhookStatusRules.WebhookOutcome.Success, false, ProviderCallbackPolicy.Decision.Refuse)]
    [InlineData(CallbackAuthenticity.Rejected, WebhookStatusRules.WebhookOutcome.Success, true, ProviderCallbackPolicy.Decision.Refuse)]
    [InlineData(CallbackAuthenticity.Verified, WebhookStatusRules.WebhookOutcome.Success, false, ProviderCallbackPolicy.Decision.Apply)]
    [InlineData(CallbackAuthenticity.Unverified, WebhookStatusRules.WebhookOutcome.Success, true, ProviderCallbackPolicy.Decision.Apply)]
    [InlineData(CallbackAuthenticity.Unverified, WebhookStatusRules.WebhookOutcome.Pending, false, ProviderCallbackPolicy.Decision.Apply)]
    [InlineData(CallbackAuthenticity.Unverified, WebhookStatusRules.WebhookOutcome.Success, false, ProviderCallbackPolicy.Decision.ConfirmWithProvider)]
    [InlineData(CallbackAuthenticity.Unverified, WebhookStatusRules.WebhookOutcome.Failure, false, ProviderCallbackPolicy.Decision.ConfirmWithProvider)]
    public void Decides(CallbackAuthenticity authenticity, WebhookStatusRules.WebhookOutcome outcome, bool sandbox, ProviderCallbackPolicy.Decision expected)
        => Assert.Equal(expected, ProviderCallbackPolicy.Decide(authenticity, outcome, Due, Due, sandbox));

    [Fact]
    public void SuccessForADifferentAmountIsRefusedEvenWhenVerified()
        => Assert.Equal(ProviderCallbackPolicy.Decision.Refuse,
            ProviderCallbackPolicy.Decide(CallbackAuthenticity.Verified, WebhookStatusRules.WebhookOutcome.Success, Due, 100, isSandbox: false));

    [Fact]
    public void UnreportedAmountIsNotAMismatch()
        => Assert.True(ProviderCallbackPolicy.AmountMatches(Due, 0));

    [Fact]
    public void ProviderMustAgreeWithTheCallback()
    {
        var paid = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = Due };
        var paidWrongAmount = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = 1 };
        var notPaid = new ProviderPaymentStatusDto { IsPaid = false };

        Assert.True(ProviderCallbackPolicy.ProviderConfirms(WebhookStatusRules.WebhookOutcome.Success, paid, Due));
        Assert.False(ProviderCallbackPolicy.ProviderConfirms(WebhookStatusRules.WebhookOutcome.Success, paidWrongAmount, Due));
        Assert.False(ProviderCallbackPolicy.ProviderConfirms(WebhookStatusRules.WebhookOutcome.Success, notPaid, Due));
        Assert.True(ProviderCallbackPolicy.ProviderConfirms(WebhookStatusRules.WebhookOutcome.Failure, notPaid, Due));
        Assert.False(ProviderCallbackPolicy.ProviderConfirms(WebhookStatusRules.WebhookOutcome.Failure, paid, Due));
    }
}

public class ProviderCallbackHandlerTests
{
    private const string Reference = "ORDER-REF-1";
    private const long Due = 50_000;

    /// <summary>An adapter whose callback parse result and status-query answer the test controls.</summary>
    private sealed class ScriptedAdapter(string code) : IProviderAdapter
    {
        public string ProviderCode => code;
        public ProviderType ProviderType => ProviderType.MobileMoney;
        public ProviderEventDto Event { get; set; } = new();
        public ProviderPaymentStatusDto Status { get; set; } = new() { IsPaid = false, RawStatus = "PENDING" };
        public int Queries { get; private set; }

        public Task<CreatePaymentResultDto> CreatePaymentAsync(CreatePaymentRequestDto request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<ProviderPaymentStatusDto> QueryPaymentAsync(string providerReference, CancellationToken cancellationToken = default)
        {
            Queries++;
            return Task.FromResult(Status);
        }

        public Task<ProviderEventDto> ParseWebhookAsync(string rawBody, IHeaderDictionary headers, CancellationToken cancellationToken = default)
            => Task.FromResult(Event);
    }

    private static async Task<(PaymentDbContext Db, PaymentIntentService Service, Guid IntentId)> ArrangeAsync(
        ScriptedAdapter adapter, bool sandbox = false)
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = Due, Status = "pending", IsSandbox = sandbox };
        db.PaymentIntents.Add(intent);
        db.PaymentAttempts.Add(new PaymentAttempt
        {
            PaymentIntentId = intent.Id,
            MerchantId = intent.MerchantId,
            ProviderCode = adapter.ProviderCode,
            ProviderReference = Reference,
            Amount = Due,
            Status = "pending",
            IsSandbox = sandbox
        });
        await db.SaveChangesAsync();

        var service = new PaymentIntentService(
            db, [adapter], null!, null!, null!, null!, null!, new ReturnSignatureService(), new TestEnvironmentContext(), NullLogger<PaymentIntentService>.Instance);
        return (db, service, intent.Id);
    }

    private static ProviderEventDto Callback(string status, CallbackAuthenticity authenticity, long amount = Due) => new()
    {
        TradeStatus = status,
        OutOrderNo = Reference,
        ProviderReference = Reference,
        AmountMinorUnits = amount,
        Authenticity = authenticity
    };

    private static async Task<string> IntentStatus(PaymentDbContext db, Guid id)
        => (await db.PaymentIntents.AsNoTracking().SingleAsync(i => i.Id == id)).Status;

    private static Task<bool> Deliver(PaymentIntentService service, string provider)
        => service.HandleWebhookNotificationAsync(provider, "{}", new HeaderDictionary());

    [Fact]
    public async Task ForgedSuccessIsIgnoredWhenTheProviderSaysNotPaid()
    {
        var adapter = new ScriptedAdapter("TELEBIRR") { Event = Callback("COMPLETED", CallbackAuthenticity.Unverified) };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "TELEBIRR"));
        Assert.Equal("pending", await IntentStatus(db, id));
        Assert.Equal(1, adapter.Queries);
    }

    [Fact]
    public async Task UnverifiedSuccessIsAppliedOnceTheProviderConfirmsIt()
    {
        var adapter = new ScriptedAdapter("TELEBIRR")
        {
            Event = Callback("COMPLETED", CallbackAuthenticity.Unverified),
            Status = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = Due, RawStatus = "COMPLETED" }
        };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.True(await Deliver(service, "TELEBIRR"));
        Assert.Equal("succeeded", await IntentStatus(db, id));
    }

    [Fact]
    public async Task ProviderConfirmingADifferentAmountIsNotEnough()
    {
        var adapter = new ScriptedAdapter("TELEBIRR")
        {
            Event = Callback("COMPLETED", CallbackAuthenticity.Unverified, amount: 0),
            Status = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = 100, RawStatus = "COMPLETED" }
        };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "TELEBIRR"));
        Assert.Equal("pending", await IntentStatus(db, id));
    }

    [Fact]
    public async Task VerifiedSuccessIsAppliedWithoutAQuery()
    {
        var adapter = new ScriptedAdapter("TELEBIRR") { Event = Callback("COMPLETED", CallbackAuthenticity.Verified) };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.True(await Deliver(service, "TELEBIRR"));
        Assert.Equal("succeeded", await IntentStatus(db, id));
        Assert.Equal(0, adapter.Queries);
    }

    [Fact]
    public async Task RejectedSignatureIsRefused()
    {
        var adapter = new ScriptedAdapter("TELEBIRR")
        {
            Event = Callback("COMPLETED", CallbackAuthenticity.Rejected),
            Status = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = Due }
        };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "TELEBIRR"));
        Assert.Equal("pending", await IntentStatus(db, id));
        Assert.Equal(0, adapter.Queries);
    }

    [Fact]
    public async Task VerifiedSuccessForTheWrongAmountIsRefused()
    {
        var adapter = new ScriptedAdapter("TELEBIRR") { Event = Callback("COMPLETED", CallbackAuthenticity.Verified, amount: 100) };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "TELEBIRR"));
        Assert.Equal("pending", await IntentStatus(db, id));
    }

    [Fact]
    public async Task StubProviderCallbacksCannotFinalizeLivePayments()
    {
        // M-PESA's adapter is a stub whose status query always says "paid", so it is never asked.
        var adapter = new ScriptedAdapter("MPESA")
        {
            Event = Callback("COMPLETED", CallbackAuthenticity.Unverified),
            Status = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = Due }
        };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "MPESA"));
        Assert.Equal("pending", await IntentStatus(db, id));
        Assert.Equal(0, adapter.Queries);
    }

    [Fact]
    public async Task SandboxCallbacksStillWorkWithoutVerification()
    {
        var adapter = new ScriptedAdapter("MPESA") { Event = Callback("COMPLETED", CallbackAuthenticity.Unverified) };
        var (db, service, id) = await ArrangeAsync(adapter, sandbox: true);

        Assert.True(await Deliver(service, "MPESA"));
        Assert.Equal("succeeded", await IntentStatus(db, id));
    }

    [Fact]
    public async Task ForgedFailureCannotFailAPaymentTheProviderSaysIsPaid()
    {
        var adapter = new ScriptedAdapter("TELEBIRR")
        {
            Event = Callback("FAILED", CallbackAuthenticity.Unverified),
            Status = new ProviderPaymentStatusDto { IsPaid = true, PaidAmountMinorUnits = Due }
        };
        var (db, service, id) = await ArrangeAsync(adapter);

        Assert.False(await Deliver(service, "TELEBIRR"));
        Assert.Equal("pending", await IntentStatus(db, id));
    }
}

public class TelebirrCallbackSignatureTests
{
    private static (string Private, string Public) Keys()
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }

    private static TelebirrAdapter Adapter(TelebirrRsaSigner signer)
        => new(new HttpClient(), new TelebirrOptions(), signer, null, NullLogger<TelebirrAdapter>.Instance);

    /// <summary>A callback signed the way Telebirr signs it: canonical non-empty fields, RSA-SHA256.</summary>
    private static string SignedCallback(TelebirrRsaSigner telebirr, string status = "Completed", string amount = "500.00")
    {
        var fields = new Dictionary<string, string>
        {
            ["outOrderNo"] = "ORDER-REF-1",
            ["tradeNo"] = "TB-778899",
            ["tradeStatus"] = status,
            ["totalAmount"] = amount,
            ["notifyTime"] = "1762851600000"
        };
        var json = new JsonObject();
        foreach (var (k, v) in fields) json[k] = v;
        json["sign"] = telebirr.Sign(fields);
        return json.ToJsonString();
    }

    [Fact]
    public async Task ValidSignatureIsVerified()
    {
        var (priv, pub) = Keys();
        var telebirr = new TelebirrRsaSigner(priv, pub); // Telebirr's key pair (we hold its public half)

        var evt = await Adapter(new TelebirrRsaSigner(string.Empty, pub)).ParseWebhookAsync(SignedCallback(telebirr), new HeaderDictionary());

        Assert.Equal(CallbackAuthenticity.Verified, evt.Authenticity);
        Assert.Equal("ORDER-REF-1", evt.OutOrderNo);
    }

    [Fact]
    public async Task TamperedCallbackIsRejected()
    {
        var (priv, pub) = Keys();
        var tampered = SignedCallback(new TelebirrRsaSigner(priv, pub), status: "Failure").Replace("Failure", "Completed");

        var evt = await Adapter(new TelebirrRsaSigner(string.Empty, pub)).ParseWebhookAsync(tampered, new HeaderDictionary());

        Assert.Equal(CallbackAuthenticity.Rejected, evt.Authenticity);
    }

    [Fact]
    public async Task CallbackSignedByAnotherKeyIsRejected()
    {
        var (attackerPriv, attackerPub) = Keys();
        var (_, telebirrPub) = Keys();
        var forged = SignedCallback(new TelebirrRsaSigner(attackerPriv, attackerPub));

        var evt = await Adapter(new TelebirrRsaSigner(string.Empty, telebirrPub)).ParseWebhookAsync(forged, new HeaderDictionary());

        Assert.Equal(CallbackAuthenticity.Rejected, evt.Authenticity);
    }

    [Theory]
    [InlineData("""{"outOrderNo":"ORDER-REF-1","tradeStatus":"Completed"}""")]
    [InlineData("""{"outOrderNo":"ORDER-REF-1","tradeStatus":"Completed","sign":"not-base64!"}""")]
    public async Task MissingOrMalformedSignatureIsRejectedWhenAKeyIsConfigured(string body)
    {
        var (_, pub) = Keys();
        var evt = await Adapter(new TelebirrRsaSigner(string.Empty, pub)).ParseWebhookAsync(body, new HeaderDictionary());
        Assert.Equal(CallbackAuthenticity.Rejected, evt.Authenticity);
    }

    [Fact]
    public async Task WithoutTelebirrsPublicKeyTheCallbackIsUnverified()
    {
        var (priv, pub) = Keys();
        var evt = await Adapter(new TelebirrRsaSigner(new TelebirrOptions())).ParseWebhookAsync(
            SignedCallback(new TelebirrRsaSigner(priv, pub)), new HeaderDictionary());
        Assert.Equal(CallbackAuthenticity.Unverified, evt.Authenticity);
    }
}

public class CybersourceCallbackTests
{
    [Fact]
    public async Task MissingDecisionIsNotAnAcceptance()
    {
        var adapter = new CybersourceAdapter(new HttpClient(), NullLogger<CybersourceAdapter>.Instance);
        var evt = await adapter.ParseWebhookAsync("""{"reference_number":"R1"}""", new HeaderDictionary());
        Assert.Equal(WebhookStatusRules.WebhookOutcome.Pending, WebhookStatusRules.Classify(evt.TradeStatus));
    }
}
