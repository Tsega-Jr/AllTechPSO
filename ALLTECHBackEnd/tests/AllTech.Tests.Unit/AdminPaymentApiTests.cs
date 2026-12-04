using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Implementation.Services.Admin;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

public class AdminPaymentApiTests
{
    private static PaymentDbContext Db() =>
        new(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private static (PaymentDbContext db, AdminPaymentQueryService queries, AdminPaymentCommandService commands, PayoutService payouts) Harness()
    {
        var db = Db();
        var fees = new FeeCalculatorService(db);
        var ledger = new LedgerService(db, fees, NullLogger<LedgerService>.Instance);
        var outbox = new NoopOutbox();
        var refunds = new RefundService(db, ledger, outbox,
            new TransactionEventService(db, NullLogger<TransactionEventService>.Instance),
            NullLogger<RefundService>.Instance);
        var payouts = new PayoutService(db, ledger, outbox, NullLogger<PayoutService>.Instance);
        var settlements = new SettlementService(db, ledger, NullLogger<SettlementService>.Instance);
        var recon = new ReconciliationService(db, NullLogger<ReconciliationService>.Instance);
        var risk = new RiskService(db, NullLogger<RiskService>.Instance);
        var queries = new AdminPaymentQueryService(db, ledger, risk);
        var commands = new AdminPaymentCommandService(
            db, refunds, payouts, settlements, recon, queries, NullLogger<AdminPaymentCommandService>.Instance, outbox);
        return (db, queries, commands, payouts);
    }

    [Fact]
    public async Task ListPaymentAttempts_FiltersPaginatesAndIncludesRelatedTransaction()
    {
        var (db, queries, _, _) = Harness();
        var merchantId = Guid.NewGuid();
        var intent = new PaymentIntent { MerchantId = merchantId, Amount = 500, Currency = "ETB" };
        var older = new PaymentAttempt
        {
            PaymentIntent = intent,
            MerchantId = merchantId,
            ProviderCode = "visa",
            AttemptNumber = 1,
            Status = "failed",
            Amount = 500,
            Currency = "ETB",
            ProviderReference = "old-ref",
            StartedAt = DateTime.UtcNow.AddMinutes(-2)
        };
        var newer = new PaymentAttempt
        {
            PaymentIntent = intent,
            MerchantId = merchantId,
            ProviderCode = "visa",
            AttemptNumber = 2,
            Status = "failed",
            Amount = 500,
            Currency = "ETB",
            ProviderReference = "new-ref",
            StartedAt = DateTime.UtcNow.AddMinutes(-1)
        };
        db.PaymentIntents.Add(intent);
        db.PaymentAttempts.AddRange(older, newer);
        db.Transactions.AddRange(
            new Transaction
            {
                MerchantId = merchantId,
                PaymentIntentId = intent.Id,
                PaymentAttemptId = older.Id,
                Type = "charge",
                Status = "failed",
                Amount = 500,
                Currency = "ETB",
                ProviderReference = "old-ref"
            },
            new Transaction
            {
                MerchantId = merchantId,
                PaymentIntentId = intent.Id,
                PaymentAttemptId = newer.Id,
                Type = "charge",
                Status = "failed",
                Amount = 500,
                Currency = "ETB",
                ProviderReference = "new-ref"
            });
        await db.SaveChangesAsync();

        var page = await queries.ListPaymentAttemptsAsync(new AdminPaymentAttemptFilter(
            PageNumber: 1,
            PageSize: 1,
            Provider: "visa",
            Status: "failed",
            Currency: "ETB",
            Type: "charge"));

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(2, page.TotalPages);
        Assert.Single(page.Items);
        Assert.Equal(newer.Id, page.Items[0].Id);
        Assert.Equal("charge", page.Items[0].TransactionType);
        Assert.Equal("failed", page.Items[0].TransactionStatus);
        Assert.Equal("new-ref", page.Items[0].TransactionReference);
        Assert.Equal(500L, page.Items[0].TransactionAmount!.Value);
        Assert.Equal("ETB", page.Items[0].TransactionCurrency);

        var secondPage = await queries.ListPaymentAttemptsAsync(new AdminPaymentAttemptFilter(
            PageNumber: 2,
            PageSize: 1,
            Provider: "visa",
            Status: "failed",
            Currency: "ETB",
            Type: "charge"));
        Assert.Single(secondPage.Items);
        Assert.Equal(older.Id, secondPage.Items[0].Id);
    }

    [Fact]
    public async Task ApproveRefund_Rejects_Amount_Greater_Than_Remaining()
    {
        var (db, _, commands, _) = Harness();
        var merchantId = Guid.NewGuid();
        var intent = new PaymentIntent { MerchantId = merchantId, Amount = 10_000, Currency = "ETB", Status = "succeeded" };
        db.PaymentIntents.Add(intent);
        db.LedgerAccounts.Add(new LedgerAccount { MerchantId = merchantId, Type = "merchant_balance", Currency = "ETB", Name = "Merchant" });
        db.Transactions.Add(new Transaction
        {
            MerchantId = merchantId,
            PaymentIntentId = intent.Id,
            Type = "refund",
            Status = "pending_approval",
            Amount = 25_000,
            Currency = "ETB"
        });
        await db.SaveChangesAsync();
        var refundId = db.Transactions.Single(t => t.Type == "refund").Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            commands.ApproveRefundAsync(refundId, new AdminRefundDecisionRequest("ok", null, "apr-1"), "tester"));
        Assert.Equal("refund.exceeds_balance", ex.Code);
    }

    [Fact]
    public async Task ApproveRefund_Is_Idempotent_When_Already_Succeeded()
    {
        var (db, _, commands, _) = Harness();
        var merchantId = Guid.NewGuid();
        var intent = new PaymentIntent { MerchantId = merchantId, Amount = 10_000, Currency = "ETB", Status = "succeeded" };
        db.PaymentIntents.Add(intent);
        var refund = new Transaction
        {
            MerchantId = merchantId,
            PaymentIntentId = intent.Id,
            Type = "refund",
            Status = "succeeded",
            Amount = 1_000,
            Currency = "ETB",
            SettledToLedger = true
        };
        db.Transactions.Add(refund);
        await db.SaveChangesAsync();

        var first = await commands.ApproveRefundAsync(refund.Id, new AdminRefundDecisionRequest(null, "idem-1", "apr"), "tester");
        var second = await commands.ApproveRefundAsync(refund.Id, new AdminRefundDecisionRequest(null, "idem-1", "apr"), "tester");
        Assert.Equal("succeeded", first.Status);
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, db.Transactions.Count(t => t.Type == "refund"));
    }

    [Fact]
    public async Task ApprovePayout_Rejects_Insufficient_Balance()
    {
        var (db, _, commands, _) = Harness();
        var merchantId = Guid.NewGuid();
        db.Payouts.Add(new Payout
        {
            MerchantId = merchantId,
            Amount = 50_000_00,
            Currency = "ETB",
            Status = "pending_approval",
            DestinationType = "bank_account",
            DestinationRef = "1234567890"
        });
        await db.SaveChangesAsync();
        var payoutId = db.Payouts.Single().Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            commands.ApprovePayoutAsync(payoutId, new AdminReasonRequest("ok", null, "apr"), "tester"));
        Assert.Equal("payout.insufficient_balance", ex.Code);
    }

    [Fact]
    public async Task RetryPayout_Rejects_Unknown_Outcome()
    {
        var (db, _, commands, _) = Harness();
        db.Payouts.Add(new Payout
        {
            MerchantId = Guid.NewGuid(),
            Amount = 1000,
            Currency = "ETB",
            Status = "in_transit",
            DestinationType = "bank_account",
            DestinationRef = "1234567890"
        });
        await db.SaveChangesAsync();
        var id = db.Payouts.Single().Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            commands.RetryPayoutAsync(id, new AdminPayoutRetryRequest("retry", null, null), "tester"));
        Assert.Equal("payout.unknown_outcome", ex.Code);
    }

    [Fact]
    public async Task RetryPayout_Rejects_Already_Paid()
    {
        var (db, _, commands, _) = Harness();
        db.Payouts.Add(new Payout
        {
            MerchantId = Guid.NewGuid(),
            Amount = 1000,
            Currency = "ETB",
            Status = "paid",
            DestinationType = "bank_account",
            DestinationRef = "1234567890"
        });
        await db.SaveChangesAsync();
        var id = db.Payouts.Single().Id;

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            commands.RetryPayoutAsync(id, new AdminPayoutRetryRequest("retry", null, null), "tester"));
        Assert.Equal("payout.already_paid", ex.Code);
    }

    [Fact]
    public async Task RecalculateSettlement_Is_Idempotent_On_Totals()
    {
        var (db, _, commands, _) = Harness();
        var merchantId = Guid.NewGuid();
        db.Transactions.Add(new Transaction
        {
            MerchantId = merchantId,
            Type = "charge",
            Status = "succeeded",
            Amount = 10_000,
            FeeAmount = 150,
            Currency = "ETB",
            SettledToLedger = true
        });
        db.SettlementBatches.Add(new SettlementBatch
        {
            MerchantId = merchantId,
            BatchReference = "SETTLE-TEST",
            PeriodStartUtc = DateTime.UtcNow.AddDays(-1),
            PeriodEndUtc = DateTime.UtcNow,
            GrossAmountMinorUnits = 1,
            FeeAmountMinorUnits = 1,
            NetAmountMinorUnits = 1,
            Currency = "ETB",
            Status = SettlementBatchStatus.Calculated,
            ItemCount = 1
        });
        await db.SaveChangesAsync();
        var id = db.SettlementBatches.Single().Id;

        var first = await commands.RecalculateSettlementAsync(id, new AdminSettlementRecalculationRequest(null, "ETB", "idem", "apr"), "tester");
        var second = await commands.RecalculateSettlementAsync(id, new AdminSettlementRecalculationRequest(null, "ETB", "idem", "apr"), "tester");
        Assert.Equal(first.GrossAmount, second.GrossAmount);
        Assert.Equal(first.NetAmount, second.NetAmount);
        Assert.Equal(1, db.SettlementBatches.Count());
        Assert.Equal(1, db.Transactions.Count(t => t.Type == "charge"));
    }

    [Fact]
    public async Task LedgerAdjustment_Rejects_Invalid_Amount()
    {
        var (_, _, commands, _) = Harness();
        var ex = await Assert.ThrowsAsync<DomainException>(() => commands.PostLedgerAdjustmentAsync(
            new AdminLedgerAdjustmentRequest(Guid.NewGuid(), Guid.NewGuid(), 0, "ETB", "fix", null, "k1", null), "tester"));
        Assert.Equal("ledger.invalid_amount", ex.Code);
    }

    [Fact]
    public async Task LedgerAdjustment_Is_Idempotent_And_Balanced()
    {
        var (db, queries, commands, _) = Harness();
        var debit = new LedgerAccount { Type = "merchant_balance", Currency = "ETB", Name = "Merchant", MerchantId = Guid.NewGuid() };
        var credit = new LedgerAccount { Type = "suspense", Currency = "ETB", Name = "Suspense" };
        db.LedgerAccounts.AddRange(debit, credit);
        await db.SaveChangesAsync();

        var request = new AdminLedgerAdjustmentRequest(debit.Id, credit.Id, 500, "ETB", "manual correction", debit.MerchantId, "adj-1", "apr-9");
        var first = await commands.PostLedgerAdjustmentAsync(request, "tester");
        var second = await commands.PostLedgerAdjustmentAsync(request, "tester");
        Assert.Equal(first.Id, second.Id);
        Assert.Equal(1, db.Transactions.Count(t => t.Type == "adjustment"));
        var entries = await queries.GetLedgerEntriesForTransactionAsync(first.TransactionId!.Value);
        Assert.Equal(entries.Where(e => e.EntryType == "debit").Sum(e => e.Amount),
            entries.Where(e => e.EntryType == "credit").Sum(e => e.Amount));
    }

    [Fact]
    public async Task Transaction_List_Filters_At_Database_Level()
    {
        var (db, queries, _, _) = Harness();
        var merchant = Guid.NewGuid();
        db.Transactions.AddRange(
            new Transaction { MerchantId = merchant, Type = "charge", Status = "succeeded", Amount = 100, Currency = "ETB" },
            new Transaction { MerchantId = merchant, Type = "charge", Status = "failed", Amount = 200, Currency = "ETB", FailureMessage = "insufficient" },
            new Transaction { MerchantId = Guid.NewGuid(), Type = "charge", Status = "succeeded", Amount = 300, Currency = "ETB" });
        await db.SaveChangesAsync();

        var page = await queries.ListTransactionsAsync(new AdminTransactionFilter
        {
            MerchantId = merchant,
            Status = "failed",
            FailureReason = "insufficient",
            PageNumber = 1,
            PageSize = 25
        });
        Assert.Equal(1, page.TotalCount);
        Assert.Equal("failed", page.Items[0].Status);
    }

    [Fact]
    public async Task Payout_Response_Masks_Beneficiary()
    {
        var (db, queries, _, _) = Harness();
        db.Payouts.Add(new Payout
        {
            MerchantId = Guid.NewGuid(),
            Amount = 1000,
            Currency = "ETB",
            Status = "pending",
            DestinationType = "bank_account",
            DestinationRef = "1234567890"
        });
        await db.SaveChangesAsync();
        var dto = await queries.GetPayoutAsync(db.Payouts.Single().Id);
        Assert.DoesNotContain("1234567890", dto.MaskedBeneficiary);
        Assert.Contains("bank_account", dto.MaskedBeneficiary);
    }

    [Fact]
    public async Task HoldRefund_Rejects_Posted_Refund()
    {
        var (db, _, commands, _) = Harness();
        var refund = new Transaction { MerchantId = Guid.NewGuid(), Type = "refund", Status = "succeeded", Amount = 100, Currency = "ETB", SettledToLedger = true };
        db.Transactions.Add(refund);
        await db.SaveChangesAsync();
        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            commands.HoldRefundAsync(refund.Id, new AdminRefundDecisionRequest("hold", null, null), "tester"));
        Assert.Equal("refund.already_processed", ex.Code);
    }

    private static AdminPaymentQueryService QueriesFor(PaymentDbContext db, bool sandbox)
    {
        var ledger = new LedgerService(db, new FeeCalculatorService(db), NullLogger<LedgerService>.Instance);
        var risk = new RiskService(db, NullLogger<RiskService>.Instance);
        return new AdminPaymentQueryService(db, ledger, risk, new FakeEnvironmentContext(sandbox));
    }

    [Fact]
    public async Task ListTransactions_Only_Returns_Rows_For_The_Requested_Environment()
    {
        var db = Db();
        var merchantId = Guid.NewGuid();
        db.Transactions.Add(new Transaction { MerchantId = merchantId, Type = "charge", Status = "succeeded", Amount = 1_000, Currency = "ETB", IsSandbox = false });
        db.Transactions.Add(new Transaction { MerchantId = merchantId, Type = "charge", Status = "succeeded", Amount = 2_000, Currency = "ETB", IsSandbox = true });
        await db.SaveChangesAsync();

        var live = await QueriesFor(db, sandbox: false).ListTransactionsAsync(new AdminTransactionFilter { MerchantId = merchantId });
        var sandbox = await QueriesFor(db, sandbox: true).ListTransactionsAsync(new AdminTransactionFilter { MerchantId = merchantId });

        Assert.Equal(1, live.TotalCount);
        Assert.Equal(1_000, live.Items[0].Amount);
        Assert.Equal(1, sandbox.TotalCount);
        Assert.Equal(2_000, sandbox.Items[0].Amount);
    }

    private sealed class NoopOutbox : IOutboxService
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
