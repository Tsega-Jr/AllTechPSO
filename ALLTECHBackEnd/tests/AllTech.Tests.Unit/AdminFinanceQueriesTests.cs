using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Admin;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class AdminFinanceQueriesTests
{
    private static PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static Transaction Tx(Guid merchantId, string status, long amount, DateTime createdAt, Guid? intentId = null) => new()
    {
        MerchantId = merchantId,
        Type = "charge",
        Status = status,
        Amount = amount,
        Currency = "ETB",
        PaymentIntentId = intentId,
        CreatedAtUtc = createdAt
    };

    [Fact]
    public async Task ListTransactions_FiltersByMerchantAndStatus_AndPagesNewestFirst()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        var other = Guid.NewGuid();
        var now = DateTime.UtcNow;

        db.Transactions.AddRange(
            Tx(merchant, "succeeded", 100, now.AddMinutes(-3)),
            Tx(merchant, "succeeded", 200, now.AddMinutes(-1)),
            Tx(merchant, "failed", 300, now.AddMinutes(-2)),
            Tx(other, "succeeded", 400, now));
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var result = await queries.ListTransactionsAsync(new AdminTransactionFilter(
            MerchantId: merchant,
            Status: "succeeded",
            Paging: new AdminPageRequest(1, 10)));

        Assert.Equal(2, result.TotalCount);
        Assert.Equal(new long[] { 200, 100 }, result.Items.Select(t => t.Amount).ToArray());
        Assert.All(result.Items, t => Assert.Equal(merchant, t.MerchantId));
    }

    [Fact]
    public async Task ListTransactions_PagesWithTotals()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        var now = DateTime.UtcNow;
        for (var i = 0; i < 5; i++)
        {
            db.Transactions.Add(Tx(merchant, "succeeded", i, now.AddMinutes(-i)));
        }
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var page2 = await queries.ListTransactionsAsync(new AdminTransactionFilter(Paging: new AdminPageRequest(2, 2)));

        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(3, page2.TotalPages);
        Assert.Equal(2, page2.Items.Count);
        Assert.Equal(2, page2.Page);
    }

    [Fact]
    public async Task ListTransactions_ClampsPagingToSafeBounds()
    {
        await using var db = CreateDbContext();
        var queries = new AdminFinanceQueries(db);

        var result = await queries.ListTransactionsAsync(new AdminTransactionFilter(Paging: new AdminPageRequest(0, 10_000)));

        Assert.Equal(1, result.Page);
        Assert.Equal(200, result.PageSize);
        Assert.Equal(0, result.TotalPages);
    }

    [Fact]
    public async Task GetTransactionAttempts_ReturnsNullForUnknownTransaction()
    {
        await using var db = CreateDbContext();
        var queries = new AdminFinanceQueries(db);

        Assert.Null(await queries.GetTransactionAttemptsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task GetTransactionAttempts_ReturnsAttemptsOfTheSameIntentInOrder()
    {
        await using var db = CreateDbContext();
        var intentId = Guid.NewGuid();
        var merchant = Guid.NewGuid();
        var tx = Tx(merchant, "failed", 500, DateTime.UtcNow, intentId);
        db.Transactions.Add(tx);
        db.PaymentAttempts.AddRange(
            new PaymentAttempt { PaymentIntentId = intentId, MerchantId = merchant, AttemptNumber = 2, Status = "succeeded", Amount = 500, Currency = "ETB" },
            new PaymentAttempt { PaymentIntentId = intentId, MerchantId = merchant, AttemptNumber = 1, Status = "failed", Amount = 500, Currency = "ETB" });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var attempts = await queries.GetTransactionAttemptsAsync(tx.Id);

        Assert.NotNull(attempts);
        Assert.Equal(new[] { 1, 2 }, attempts!.Select(a => a.AttemptNumber).ToArray());
    }

    [Fact]
    public async Task GetTransactionLedgerEntries_ReturnsOnlyEntriesLinkedToTheTransaction()
    {
        await using var db = CreateDbContext();
        var tx = Tx(Guid.NewGuid(), "succeeded", 900, DateTime.UtcNow);
        db.Transactions.Add(tx);
        db.LedgerEntries.AddRange(
            new LedgerEntry { AccountId = Guid.NewGuid(), TransactionId = tx.Id, Amount = 900, Currency = "ETB", EntryType = "debit" },
            new LedgerEntry { AccountId = Guid.NewGuid(), TransactionId = Guid.NewGuid(), Amount = 1, Currency = "ETB", EntryType = "credit" });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var entries = await queries.GetTransactionLedgerEntriesAsync(tx.Id);

        Assert.NotNull(entries);
        var single = Assert.Single(entries!);
        Assert.Equal(900, single.Amount);
    }

    [Fact]
    public async Task GetPaymentIntentTransactions_ReturnsNullForUnknownIntent()
    {
        await using var db = CreateDbContext();
        var queries = new AdminFinanceQueries(db);

        Assert.Null(await queries.GetPaymentIntentTransactionsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task ListPayouts_FiltersByStatus()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        db.Payouts.AddRange(
            new Payout { MerchantId = merchant, Amount = 10, Currency = "ETB", Status = "held" },
            new Payout { MerchantId = merchant, Amount = 20, Currency = "ETB", Status = "paid" });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var held = await queries.ListPayoutsAsync(new AdminPayoutFilter(Status: "held"));

        var single = Assert.Single(held.Items);
        Assert.Equal("held", single.Status);
    }

    [Fact]
    public async Task ListSettlements_ParsesStatusNameCaseInsensitively()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        db.SettlementBatches.AddRange(
            new SettlementBatch { MerchantId = merchant, BatchReference = "B1", Currency = "ETB", Status = SettlementBatchStatus.Pending },
            new SettlementBatch { MerchantId = merchant, BatchReference = "B2", Currency = "ETB", Status = SettlementBatchStatus.PaidOut });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var result = await queries.ListSettlementsAsync(new AdminSettlementFilter(Status: "paidout"));

        var single = Assert.Single(result.Items);
        Assert.Equal("B2", single.BatchReference);
    }

    [Fact]
    public async Task ListReconciliationExceptions_ReturnsOnlyItemsWithAnExceptionStatus()
    {
        await using var db = CreateDbContext();
        var statementId = Guid.NewGuid();
        db.ReconciliationItems.AddRange(
            new ReconciliationItem { StatementId = statementId, ProviderCode = "telebirr", ProviderAmount = 100, Currency = "ETB", MatchStatus = "matched" },
            new ReconciliationItem { StatementId = statementId, ProviderCode = "telebirr", ProviderAmount = 250, Currency = "ETB", MatchStatus = "unmatched", ExceptionStatus = "open" });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var result = await queries.ListReconciliationExceptionsAsync(new AdminReconciliationExceptionFilter());

        var single = Assert.Single(result.Items);
        Assert.Equal(250, single.ProviderAmount);
        Assert.Equal("open", single.ExceptionStatus);
    }

    [Fact]
    public async Task ListLedgerEntries_FiltersByCurrency()
    {
        await using var db = CreateDbContext();
        var account = Guid.NewGuid();
        db.LedgerEntries.AddRange(
            new LedgerEntry { AccountId = account, Amount = 1, Currency = "ETB" },
            new LedgerEntry { AccountId = account, Amount = 2, Currency = "USD" });
        await db.SaveChangesAsync();

        var queries = new AdminFinanceQueries(db);
        var result = await queries.ListLedgerEntriesAsync(new AdminLedgerEntryFilter(Currency: "USD"));

        Assert.Equal(2, Assert.Single(result.Items).Amount);
    }
}
