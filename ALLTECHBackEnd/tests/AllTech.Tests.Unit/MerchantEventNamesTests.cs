using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Merchants.Implementation.Developer.Constants;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Implementation.Services.Admin;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

/// <summary>
/// Merchants receive events under the names the portal lets them subscribe to and documents:
/// refund.completed, settlement.paid and payment.expired.
/// </summary>
public class MerchantEventNamesTests
{
    private sealed class LiveEnvironment : IEnvironmentContext
    {
        public AppEnvironment Current => AppEnvironment.Production;
        public bool IsSandbox => false;
    }

    private static PaymentDbContext Db()
        => new(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static OutboxService Outbox(PaymentDbContext db) => new(db, new LiveEnvironment(), NullLogger<OutboxService>.Instance);

    private static RegisteredWebhookEndpointDto SubscribedTo(string subscription, bool sandbox = false)
        => new(Guid.NewGuid(), "https://shop.example.com/AllTech", true, sandbox, "whsec_live_x", [subscription]);

    private static JsonElement Data(OutboxMessage message) => JsonDocument.Parse(message.PayloadJson).RootElement.GetProperty("data");

    [Fact]
    public async Task RefundIsSentAsRefundCompletedWithTheRefundsDetails()
    {
        var db = Db();
        var ledger = new LedgerService(db, new FeeCalculatorService(db), NullLogger<LedgerService>.Instance);
        var refunds = new RefundService(db, ledger, Outbox(db),
            new TransactionEventService(db, NullLogger<TransactionEventService>.Instance), NullLogger<RefundService>.Instance);
        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = 10_000, Currency = "ETB", Status = "succeeded", MerchantOrderId = "ORD-1" };
        db.PaymentIntents.Add(intent);
        await db.SaveChangesAsync();

        var refund = await refunds.CreateRefundAsync(new CreateRefundRequestDto { PaymentIntentId = intent.Id, Amount = 4_000, Reason = "Changed mind" });

        var message = await db.OutboxMessages.SingleAsync();
        Assert.Equal("refund.completed", message.EventType);
        Assert.True(OutboxService.IsForRegisteredEndpoints(message));
        Assert.True(WebhookEndpointRouting.Receives(SubscribedTo("RefundCompleted"), message.EventType, isSandbox: false));
        Assert.False(WebhookEndpointRouting.Receives(SubscribedTo("PaymentSucceeded"), message.EventType, isSandbox: false));

        var data = Data(message);
        Assert.Equal(refund.Id, data.GetProperty("id").GetGuid());
        Assert.Equal(intent.Id, data.GetProperty("paymentId").GetGuid());
        Assert.Equal("ORD-1", data.GetProperty("merchantOrderId").GetString());
        Assert.Equal(4_000, data.GetProperty("amount").GetInt64());
        Assert.Equal("Changed mind", data.GetProperty("reason").GetString());
        Assert.Equal("partially_refunded", data.GetProperty("paymentStatus").GetString());
        Assert.Equal(4_000, data.GetProperty("totalRefunded").GetInt64());
        Assert.Equal(6_000, data.GetProperty("refundableRemaining").GetInt64());
    }

    [Fact]
    public async Task StaffApprovedRefundAlsoNotifiesTheMerchantOnce()
    {
        var db = Db();
        var outbox = Outbox(db);
        var fees = new FeeCalculatorService(db);
        var ledger = new LedgerService(db, fees, NullLogger<LedgerService>.Instance);
        var refunds = new RefundService(db, ledger, outbox, new TransactionEventService(db, NullLogger<TransactionEventService>.Instance), NullLogger<RefundService>.Instance);
        var payouts = new PayoutService(db, ledger, outbox, NullLogger<PayoutService>.Instance);
        var risk = new RiskService(db, NullLogger<RiskService>.Instance);
        var queries = new AdminPaymentQueryService(db, ledger, risk);
        var commands = new AdminPaymentCommandService(db, refunds, payouts,
            new SettlementService(db, ledger, NullLogger<SettlementService>.Instance),
            new ReconciliationService(db, NullLogger<ReconciliationService>.Instance),
            queries, NullLogger<AdminPaymentCommandService>.Instance, outbox);

        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = 10_000, Currency = "ETB", Status = "succeeded" };
        db.PaymentIntents.Add(intent);
        var refund = new Transaction
        {
            MerchantId = intent.MerchantId,
            PaymentIntentId = intent.Id,
            Type = "refund",
            Status = "pending_approval",
            Amount = 2_500,
            Currency = "ETB",
            SettledToLedger = true,
            Description = "Internal note from staff"
        };
        db.Transactions.Add(refund);
        await db.SaveChangesAsync();

        await commands.ApproveRefundAsync(refund.Id, new AdminRefundDecisionRequest("ok", "idem-1", "apr-1"), "staff@AllTech");
        await commands.ApproveRefundAsync(refund.Id, new AdminRefundDecisionRequest("ok", "idem-1", "apr-1"), "staff@AllTech");

        var message = await db.OutboxMessages.SingleAsync();
        Assert.Equal("refund.completed", message.EventType);
        Assert.Equal(2_500, Data(message).GetProperty("amount").GetInt64());
        Assert.DoesNotContain("staff", message.PayloadJson, StringComparison.OrdinalIgnoreCase); // staff notes stay internal
    }

    [Fact]
    public async Task PaidPayoutIsSentAsSettlementPaidInItsOwnMode()
    {
        var db = Db();
        var payout = new Payout { MerchantId = Guid.NewGuid(), Amount = 50_000, Status = "paid", IsSandbox = true };

        // The service runs in a live context (admin/background), but the payout is a test payout.
        var message = await Outbox(db).EnqueuePayoutEventAsync(payout, "settlement.paid");

        Assert.True(OutboxService.IsForRegisteredEndpoints(message));
        Assert.True(WebhookEndpointRouting.IsSandboAllTechload(message.PayloadJson));
        Assert.True(WebhookEndpointRouting.Receives(SubscribedTo("SettlementPaid", sandbox: true), message.EventType, isSandbox: true));
    }

    [Fact]
    public async Task ExpiredPaymentReachesEndpointsSubscribedToPaymentExpired()
    {
        var db = Db();
        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = 1_000, Status = "expired" };

        var message = await Outbox(db).EnqueuePaymentEventAsync(intent, "payment.expired");

        Assert.True(WebhookEndpointRouting.Receives(SubscribedTo("PaymentExpired"), message.EventType, isSandbox: false));
        Assert.False(WebhookEndpointRouting.Receives(SubscribedTo("PaymentFailed"), message.EventType, isSandbox: false));
    }

    [Fact]
    public void PortalCatalogOffersPaymentExpired()
    {
        Assert.Contains(EventCatalog.PaymentExpired, EventCatalog.All);
        Assert.True(EventCatalog.TryMapToEnum("payment.expired", out var type));
        Assert.Equal(WebhookEventType.PaymentExpired, type);
        Assert.Equal("payment.expired", EventCatalog.ToEventCode(WebhookEventType.PaymentExpired));
    }

    [Fact]
    public void EverySubscribableEventHasAPaymentModuleSource()
    {
        // Each event the portal offers maps back from the name the Payment module sends.
        foreach (var code in new[] { "payment.succeeded", "payment.failed", "payment.expired", "refund.completed", "settlement.paid" })
        {
            Assert.True(EventCatalog.TryMapToEnum(code, out var type), code);
            Assert.Contains(type.ToString(), WebhookEndpointRouting.SubscriptionsFor(code));
        }
    }
}
