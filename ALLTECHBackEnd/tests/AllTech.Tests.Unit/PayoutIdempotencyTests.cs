using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

public class PayoutIdempotencyTests
{
    private static (PaymentDbContext db, PayoutService payouts) Harness()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var fees = new FeeCalculatorService(db);
        var ledger = new LedgerService(db, fees, NullLogger<LedgerService>.Instance);
        var payouts = new PayoutService(db, ledger, new RecordingOutbox(), NullLogger<PayoutService>.Instance);
        return (db, payouts);
    }

    /// <summary>A merchant with a settled ETB balance, so a payout passes the balance check.</summary>
    private static async Task<Guid> FundedMerchantAsync(PaymentDbContext db)
    {
        var merchantId = Guid.NewGuid();
        var account = new LedgerAccount { MerchantId = merchantId, Type = "merchant_balance", Currency = "ETB", Name = "Merchant" };
        db.LedgerAccounts.Add(account);
        db.LedgerEntries.Add(new LedgerEntry { AccountId = account.Id, EntryType = "credit", Amount = 100_000, Currency = "ETB" });
        await db.SaveChangesAsync();
        return merchantId;
    }

    private static CreatePayoutRequestDto Request(Guid merchantId, long amount, string? key) => new(
        MerchantId: merchantId,
        Amount: amount,
        Currency: "ETB",
        DestinationType: "bank_account",
        DestinationRef: "acct-1",
        Description: "Settlement",
        IdempotencyKey: key);

    [Fact]
    public async Task Same_Key_And_Body_Returns_The_Original_Payout_Without_A_New_One()
    {
        var (db, payouts) = Harness();
        var merchantId = await FundedMerchantAsync(db);

        var first = await payouts.RequestPayoutAsync(Request(merchantId, 1_000, "key-1"));
        var replay = await payouts.RequestPayoutAsync(Request(merchantId, 1_000, "key-1"));

        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(1, await db.Payouts.CountAsync(p => p.MerchantId == merchantId));
    }

    [Fact]
    public async Task Same_Key_With_A_Changed_Amount_Is_Refused()
    {
        var (db, payouts) = Harness();
        var merchantId = await FundedMerchantAsync(db);
        await payouts.RequestPayoutAsync(Request(merchantId, 1_000, "key-2"));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            payouts.RequestPayoutAsync(Request(merchantId, 100_000, "key-2")));

        Assert.Equal("payout.idempotency_conflict", ex.Code);
        Assert.Equal(1, await db.Payouts.CountAsync(p => p.MerchantId == merchantId));
    }

    [Fact]
    public async Task Different_Keys_Create_Separate_Payouts()
    {
        var (db, payouts) = Harness();
        var merchantId = await FundedMerchantAsync(db);

        var a = await payouts.RequestPayoutAsync(Request(merchantId, 1_000, "key-a"));
        var b = await payouts.RequestPayoutAsync(Request(merchantId, 1_000, "key-b"));

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(2, await db.Payouts.CountAsync(p => p.MerchantId == merchantId));
    }

    private sealed class RecordingOutbox : IOutboxService
    {
        public Task<OutboxMessage> EnqueuePaymentEventAsync(PaymentIntent intent, string eventType, string? webhookUrl = null, string? signingSecret = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new OutboxMessage { EventType = eventType });

        public Task<OutboxMessage> EnqueueRefundEventAsync(PaymentIntent intent, Transaction refund, string eventType, string? reason = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new OutboxMessage { EventType = eventType });

        public Task<OutboxMessage> EnqueuePayoutEventAsync(Payout payout, string eventType, string? webhookUrl = null, string? signingSecret = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new OutboxMessage { EventType = eventType });

        public Task<IReadOnlyList<OutboxMessage>> GetRecentMessagesAsync(Guid? merchantId = null, string? status = null, int limit = 50, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<OutboxMessage>>([]);

        public Task<OutboxMessage?> RetryMessageAsync(Guid messageId, CancellationToken cancellationToken = default)
            => Task.FromResult<OutboxMessage?>(null);
    }
}
