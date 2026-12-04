using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class OwnerMetricsServiceTests
{
    private static PaymentDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static PaymentIntent Intent(string status, long amount) => new()
    {
        MerchantId = Guid.NewGuid(),
        Amount = amount,
        Currency = "ETB",
        Status = status,
        CreatedAtUtc = DateTime.UtcNow
    };

    [Fact]
    public async Task Transaction_Rates_Count_Only_Terminal_Outcomes()
    {
        await using var db = CreateDbContext();
        db.PaymentIntents.AddRange(
            Intent("succeeded", 10000),
            Intent("captured", 20000),
            Intent("failed", 5000),
            Intent("created", 7000));
        await db.SaveChangesAsync();

        var service = new OwnerMetricsService(db);
        var metrics = await service.GetTransactionMetricsAsync();

        // 2 successes and 1 failure are terminal; the created intent counts toward volume only.
        Assert.Equal(0.6667m, metrics.SuccessRate);
        Assert.Equal(0.3333m, metrics.FailureRate);
        Assert.Equal(420m, metrics.TodayVolumeEtb);
        Assert.Equal(7, metrics.Series.Count);
    }

    [Fact]
    public async Task Transaction_Rates_Are_Zero_When_No_Terminal_Outcomes()
    {
        await using var db = CreateDbContext();
        db.PaymentIntents.Add(Intent("created", 5000));
        await db.SaveChangesAsync();

        var metrics = await new OwnerMetricsService(db).GetTransactionMetricsAsync();

        Assert.Equal(0m, metrics.SuccessRate);
        Assert.Equal(0m, metrics.FailureRate);
    }

    [Fact]
    public async Task Fraud_Count_Ignores_Clear_And_Reviewed_Screenings()
    {
        await using var db = CreateDbContext();
        db.SanctionsScreenings.AddRange(
            new SanctionsScreening { SubjectType = "merchant", SubjectId = Guid.NewGuid(), Result = "match" },
            new SanctionsScreening { SubjectType = "merchant", SubjectId = Guid.NewGuid(), Result = "clear" },
            new SanctionsScreening
            {
                SubjectType = "merchant",
                SubjectId = Guid.NewGuid(),
                Result = "match",
                ReviewedAt = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        var counts = await new OwnerMetricsService(db).GetFraudCountsAsync();

        Assert.Equal(1, counts.OpenFlags);
        Assert.Equal("sanctions_screenings", counts.Source);
    }
}
