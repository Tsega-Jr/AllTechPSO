using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.OwnerMetrics;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;

namespace AllTech.Tests.Unit;

/// <summary>
/// With mock data removed, the dashboard must report owner-owned sections as
/// unavailable rather than inventing numbers.
/// </summary>
public class DashboardServiceTests
{
    private static DashboardService CreateService(IOwnerMetricsService metrics)
    {
        var options = new DbContextOptionsBuilder<AdminDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new DashboardService(new AdminDbContext(options), metrics, new MemoryCache(new MemoryCacheOptions()));
    }

    [Theory]
    [InlineData(7)]
    [InlineData(30)]
    public async Task Trends_AreUnavailable_WhenPaymentMetricsAreUnavailable(int days)
    {
        var trends = await CreateService(new UnavailableOwnerMetrics()).GetTrendsAsync(days, canViewPayments: true);

        Assert.Equal("unavailable", trends.Series.Status);
        Assert.Null(trends.Series.Data);
    }

    [Fact]
    public async Task Overview_MarksPaymentOwnedCardsUnavailable_WithNoValues()
    {
        var overview = await CreateService(new UnavailableOwnerMetrics()).GetOverviewAsync(canViewPayments: true);

        foreach (var key in new[] { "volume", "successRate" })
        {
            var card = Assert.Single(overview.Kpis, k => k.Key == key);
            Assert.Equal("unavailable", card.Status);
            Assert.Null(card.Value);
        }
        Assert.Equal("unavailable", overview.RecentTransactions.Status);
    }

    [Fact]
    public async Task Overview_ConvertsPaymentFractionsToPercentages()
    {
        var metrics = new FakeOwnerMetrics
        {
            Transactions = Transactions(successRate: 0.6667m, failureRate: 0.3333m),
            Providers = new ProviderMetricsDto(
                AsOf,
                "payment",
                [new ProviderHealthSeedDto("Telebirr", "Active", "good", "120")],
                [new MethodMixSeedDto("telebirr", 0.5m), new MethodMixSeedDto("cbe", 0.5m)]),
        };

        var overview = await CreateService(metrics).GetOverviewAsync(canViewPayments: true);

        var success = Assert.Single(overview.Kpis, k => k.Key == "successRate");
        Assert.Equal("ok", success.Status);
        Assert.Equal("66.7", success.Value);
        Assert.Equal("33.3", Assert.Single(overview.Kpis, k => k.Key == "failureRate").Value);

        Assert.Equal("ok", overview.MethodMix.Status);
        Assert.All(overview.MethodMix.Data!, m => Assert.Equal(50.0m, m.Share));
        Assert.Equal(AsOf, overview.MethodMix.AsOf);

        var provider = Assert.Single(overview.ProviderHealth.Data!);
        Assert.Equal("120 ms", provider.Latency);
    }

    [Fact]
    public async Task Overview_RatesAndEmptyListsAreNoData_WhenPaymentHasNoCompletedPayments()
    {
        var metrics = new FakeOwnerMetrics
        {
            Transactions = Transactions(successRate: 0m, failureRate: 0m),
            Providers = new ProviderMetricsDto(AsOf, "payment", [], []),
        };

        var overview = await CreateService(metrics).GetOverviewAsync(canViewPayments: true);

        foreach (var key in new[] { "successRate", "failureRate" })
        {
            var card = Assert.Single(overview.Kpis, k => k.Key == key);
            Assert.Equal("no_data", card.Status);
            Assert.Null(card.Value);
        }
        Assert.Equal("ok", Assert.Single(overview.Kpis, k => k.Key == "volume").Status);
        Assert.Equal("no_data", overview.MethodMix.Status);
        Assert.Equal("no_data", overview.RecentTransactions.Status);
    }

    [Fact]
    public void BuildTrendSeries_PadsToRequestedDays_WithNullsForUnreportedAndEmptyDays()
    {
        var series = Enumerable.Range(0, 7)
            .Select(i => new TrendPointSeedDto(
                AsOf.Date.AddDays(i - 6).ToString("yyyy-MM-dd"),
                i == 3 ? 0m : 1000m + i,
                i == 3 ? 0m : 0.9m))
            .ToList();
        var data = Transactions(0.9m, 0.1m) with { Series = series };

        var points = DashboardService.BuildTrendSeries(data, 30);

        Assert.Equal(30, points.Count);
        Assert.Equal(AsOf.Date.ToString("yyyy-MM-dd"), points[^1].Date);
        Assert.All(points.Take(23), p =>
        {
            Assert.Null(p.Volume);
            Assert.Null(p.SuccessRate);
        });

        var reported = points.Skip(23).ToList();
        for (var i = 0; i < 7; i++)
        {
            Assert.Equal(series[i].Date, reported[i].Date);
            Assert.Equal(series[i].Volume, reported[i].Volume);
            Assert.Equal(i == 3 ? null : 90.0m, reported[i].SuccessRate);
        }
    }

    [Fact]
    public async Task Trends_ReturnRequestedNumberOfDays()
    {
        var metrics = new FakeOwnerMetrics { Transactions = Transactions(0.9m, 0.1m) };

        var trends = await CreateService(metrics).GetTrendsAsync(30, canViewPayments: true);

        Assert.Equal("ok", trends.Series.Status);
        Assert.Equal(30, trends.Series.Data!.Count);
        Assert.Equal(AsOf, trends.Series.AsOf);
    }

    private static readonly DateTime AsOf = new(2026, 11, 6, 9, 30, 0, DateTimeKind.Utc);

    private static TransactionMetricsDto Transactions(decimal successRate, decimal failureRate)
        => new(
            AsOf,
            "payment",
            12_500m,
            successRate,
            failureRate,
            [],
            [new TrendPointSeedDto(AsOf.Date.ToString("yyyy-MM-dd"), 12_500m, successRate)]);

    private sealed class FakeOwnerMetrics : IOwnerMetricsService
    {
        public TransactionMetricsDto? Transactions { get; init; }
        public ProviderMetricsDto? Providers { get; init; }

        public Task<OwnerReadResult<TransactionMetricsDto>> GetTransactionMetricsAsync(CancellationToken ct = default)
            => Task.FromResult(Transactions is null
                ? OwnerReadResult<TransactionMetricsDto>.Unavailable()
                : OwnerReadResult<TransactionMetricsDto>.Ok(Transactions));

        public Task<OwnerReadResult<ProviderMetricsDto>> GetProviderMetricsAsync(CancellationToken ct = default)
            => Task.FromResult(Providers is null
                ? OwnerReadResult<ProviderMetricsDto>.Unavailable()
                : OwnerReadResult<ProviderMetricsDto>.Ok(Providers));

        public Task<OwnerReadResult<MerchantCountsDto>> GetMerchantCountsAsync(CancellationToken ct = default)
            => Task.FromResult(OwnerReadResult<MerchantCountsDto>.Unavailable());
    }

    private sealed class UnavailableOwnerMetrics : IOwnerMetricsService
    {
        public Task<OwnerReadResult<TransactionMetricsDto>> GetTransactionMetricsAsync(CancellationToken ct = default)
            => Task.FromResult(OwnerReadResult<TransactionMetricsDto>.Unavailable());

        public Task<OwnerReadResult<ProviderMetricsDto>> GetProviderMetricsAsync(CancellationToken ct = default)
            => Task.FromResult(OwnerReadResult<ProviderMetricsDto>.Unavailable());

        public Task<OwnerReadResult<MerchantCountsDto>> GetMerchantCountsAsync(CancellationToken ct = default)
            => Task.FromResult(OwnerReadResult<MerchantCountsDto>.Unavailable());
    }
}
