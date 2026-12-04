using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class SandboxIsolationTests
{
    private static PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static LedgerService CreateLedger(PaymentDbContext db, bool sandbox) =>
        new(db, null!, NullLogger<LedgerService>.Instance, new FakeEnvironmentContext(sandbox));

    private static Transaction Charge(Guid merchantId, bool sandbox, long amount) => new()
    {
        MerchantId = merchantId,
        Type = "charge",
        Status = "succeeded",
        Amount = amount,
        Currency = "ETB",
        IsSandbox = sandbox,
        CreatedAtUtc = DateTime.UtcNow.AddMinutes(-5)
    };

    [Fact]
    public async Task SandboxBalance_FirstRead_OpensDemoBalance()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();

        var balance = await CreateLedger(db, sandbox: true).GetMerchantBalanceAsync(merchant, "ETB");

        Assert.Equal(LedgerService.SandboxDemoBalanceMinorUnits, balance.AvailableBalance);
    }

    [Fact]
    public async Task SandboxBalance_RepeatedReads_DoNotDoubleSeed()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        var ledger = CreateLedger(db, sandbox: true);

        await ledger.GetMerchantBalanceAsync(merchant, "ETB");
        var second = await ledger.GetMerchantBalanceAsync(merchant, "ETB");

        Assert.Equal(LedgerService.SandboxDemoBalanceMinorUnits, second.AvailableBalance);
        Assert.Equal(1, await db.LedgerEntries.CountAsync());
    }

    [Fact]
    public async Task LiveBalance_IsNeverSeededWithDemoFunds()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();

        var live = await CreateLedger(db, sandbox: false).GetMerchantBalanceAsync(merchant, "ETB");
        await CreateLedger(db, sandbox: true).GetMerchantBalanceAsync(merchant, "ETB");
        var liveAfterSandbox = await CreateLedger(db, sandbox: false).GetMerchantBalanceAsync(merchant, "ETB");

        Assert.Equal(0, live.AvailableBalance);
        Assert.Equal(0, liveAfterSandbox.AvailableBalance);
    }

    [Fact]
    public async Task FinancialSummary_LiveExcludesSandboxCharges()
    {
        await using var db = CreateDbContext();
        var merchant = Guid.NewGuid();
        db.Transactions.AddRange(
            Charge(merchant, sandbox: false, amount: 1_000),
            Charge(merchant, sandbox: true, amount: 9_999));
        await db.SaveChangesAsync();

        var liveLedger = CreateLedger(db, sandbox: false);
        var report = new FinancialReportService(db, liveLedger, NullLogger<FinancialReportService>.Instance,
            new FakeEnvironmentContext(false));

        var summary = await report.GetMerchantFinancialSummaryAsync(merchant, DateTime.UtcNow.AddDays(-1), DateTime.UtcNow);

        Assert.Equal(1_000, summary.GrossProcessedVolume);
    }

    [Fact]
    public async Task Cybersource_Live_RefusesToReportPaymentAccepted()
    {
        var adapter = new CybersourceAdapter(new System.Net.Http.HttpClient(),
            new FakeEnvironmentContext(false), NullLogger<CybersourceAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(new CreatePaymentRequestDto
        {
            AmountMinorUnits = 2_500,
            Currency = "ETB",
            PaymentReference = "ref-live-1"
        });
        var status = await adapter.QueryPaymentAsync("CS-live-1");

        Assert.False(result.Success);
        Assert.False(status.IsPaid);
    }

    [Fact]
    public async Task Cybersource_Sandbox_SimulatesAcceptance()
    {
        var adapter = new CybersourceAdapter(new System.Net.Http.HttpClient(),
            new FakeEnvironmentContext(true), NullLogger<CybersourceAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(new CreatePaymentRequestDto
        {
            AmountMinorUnits = 2_500,
            Currency = "ETB",
            PaymentReference = "ref-sbx-1"
        });

        Assert.True(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.ProviderReference));
    }
}
