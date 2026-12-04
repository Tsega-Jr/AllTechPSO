using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

/// <summary>
/// Refund balance rules. The row lock that serializes concurrent refunds is PostgreSQL-only
/// (SELECT … FOR UPDATE); the in-memory database checks the sequential behaviour it protects.
/// </summary>
public class RefundBalanceTests
{
    private static (PaymentDbContext Db, RefundService Refunds) Harness()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var ledger = new LedgerService(db, new FeeCalculatorService(db), NullLogger<LedgerService>.Instance);
        var refunds = new RefundService(db, ledger, new NoOutbox(),
            new TransactionEventService(db, NullLogger<TransactionEventService>.Instance), NullLogger<RefundService>.Instance);
        return (db, refunds);
    }

    private static async Task<Guid> PaidIntentAsync(PaymentDbContext db, long amount = 10_000, string status = "succeeded")
    {
        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = amount, Status = status };
        db.PaymentIntents.Add(intent);
        await db.SaveChangesAsync();
        return intent.Id;
    }

    private static CreateRefundRequestDto Refund(Guid intentId, long amount) => new() { PaymentIntentId = intentId, Amount = amount, Reason = "test" };

    [Fact]
    public async Task PartialRefundsCannotExceedWhatWasPaid()
    {
        var (db, refunds) = Harness();
        var id = await PaidIntentAsync(db);

        await refunds.CreateRefundAsync(Refund(id, 6_000));
        var ex = await Assert.ThrowsAsync<DomainException>(() => refunds.CreateRefundAsync(Refund(id, 4_001)));

        Assert.Equal("refund.exceeds_balance", ex.Code);
        var refunded = await db.Transactions.Where(t => t.PaymentIntentId == id && t.Type == "refund").SumAsync(t => t.Amount);
        Assert.Equal(6_000, refunded);
    }

    [Fact]
    public async Task RefundingTheRestMarksThePaymentRefunded()
    {
        var (db, refunds) = Harness();
        var id = await PaidIntentAsync(db);

        var first = await refunds.CreateRefundAsync(Refund(id, 6_000));
        var second = await refunds.CreateRefundAsync(Refund(id, 4_000));

        Assert.Equal(4_000, first.RemainingBalance);
        Assert.Equal(0, second.RemainingBalance);
        Assert.Equal("refunded", (await db.PaymentIntents.AsNoTracking().SingleAsync(i => i.Id == id)).Status);
        await Assert.ThrowsAsync<DomainException>(() => refunds.CreateRefundAsync(Refund(id, 1)));
    }

    [Fact]
    public async Task UnpaidPaymentCannotBeRefunded()
    {
        var (db, refunds) = Harness();
        var id = await PaidIntentAsync(db, status: "pending");

        var ex = await Assert.ThrowsAsync<DomainException>(() => refunds.CreateRefundAsync(Refund(id, 1)));
        Assert.Equal("refund.not_allowed", ex.Code);
        Assert.Empty(await db.Transactions.ToListAsync());
    }

    [Fact]
    public async Task UnknownPaymentIsNotFound()
    {
        var (_, refunds) = Harness();
        var ex = await Assert.ThrowsAsync<DomainException>(() => refunds.CreateRefundAsync(Refund(Guid.NewGuid(), 1)));
        Assert.Equal(404, ex.StatusCode);
    }

    private sealed class NoOutbox : IOutboxService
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

public class PaymentIntentLockSqlTests
{
    [Fact]
    public void LocksTheMappedPaymentIntentsRowById()
    {
        // Model building needs no connection; this pins the table the lock targets.
        using var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql("Host=unused;Database=unused").Options);

        Assert.Equal("SELECT 1 FROM \"payment\".\"PaymentIntents\" WHERE \"Id\" = {0} FOR UPDATE",
            PaymentDbTransactions.LockIntentSql(db));
    }
}
