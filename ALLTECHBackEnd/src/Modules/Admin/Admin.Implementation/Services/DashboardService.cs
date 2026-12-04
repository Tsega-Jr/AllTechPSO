using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Implementation.OwnerMetrics;
using AllTech.Admin.Infrastructure.DataContexts;

namespace AllTech.Admin.Implementation.Services;

public class DashboardService(
    AdminDbContext db,
    IOwnerMetricsService ownerMetrics,
    IMemoryCache cache) : IDashboardService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(60);
    // Short TTL while an owner is down, so the dashboard recovers soon after it comes back.
    private static readonly TimeSpan UnavailableCacheTtl = TimeSpan.FromSeconds(10);
    private const string TransactionMetricsCacheKey = "dashboard:owner:payment:transactions";

    public Task<DashboardOverviewDto> GetOverviewAsync(bool canViewPayments, CancellationToken ct = default)
        => cache.GetOrCreateAsync($"dashboard:overview:{canViewPayments}", async entry =>
        {
            var (overview, degraded) = await BuildOverviewAsync(canViewPayments, ct);
            entry.AbsoluteExpirationRelativeToNow = degraded ? UnavailableCacheTtl : CacheTtl;
            return overview;
        })!;

    public Task<DashboardTrendsDto> GetTrendsAsync(int days, bool canViewPayments, CancellationToken ct = default)
        => cache.GetOrCreateAsync($"dashboard:trends:{days}:{canViewPayments}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTtl;
            var now = DateTime.UtcNow;
            if (!canViewPayments)
                return new DashboardTrendsDto(days, now, DashboardSection<IReadOnlyList<TrendPointDto>>.Unavailable(now));

            var metrics = await GetTransactionMetricsAsync(ct);
            if (metrics.Status != "ok" || metrics.Data is null)
            {
                entry.AbsoluteExpirationRelativeToNow = UnavailableCacheTtl;
                return new DashboardTrendsDto(days, now, DashboardSection<IReadOnlyList<TrendPointDto>>.Unavailable(metrics.AsOf));
            }

            var series = BuildTrendSeries(metrics.Data, days);
            var section = series.All(p => p.Volume is null && p.SuccessRate is null)
                ? DashboardSection<IReadOnlyList<TrendPointDto>>.NoData(metrics.Data.AsOf)
                : DashboardSection<IReadOnlyList<TrendPointDto>>.Ok(series, metrics.Data.AsOf);
            return new DashboardTrendsDto(days, now, section);
        })!;

    public Task<DashboardSection<IReadOnlyList<ProviderHealthDto>>> GetProviderHealthAsync(
        bool canViewPayments,
        CancellationToken ct = default)
        => cache.GetOrCreateAsync($"dashboard:providers:{canViewPayments}", async entry =>
        {
            var section = await LoadProviderHealthAsync(canViewPayments, ct);
            entry.AbsoluteExpirationRelativeToNow =
                canViewPayments && section.Status == "unavailable" ? UnavailableCacheTtl : CacheTtl;
            return section;
        })!;

    public Task<DashboardSection<WorkQueueDto>> GetWorkQueueAsync(CancellationToken ct = default)
        => cache.GetOrCreateAsync("dashboard:work-queue", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheTtl;
            return await LoadWorkQueueAsync(ct);
        })!;

    /// <summary>Payment reports rates and shares as 0..1 fractions; the dashboard shows percentages.</summary>
    public static decimal ToPercent(decimal fraction) => Math.Round(fraction * 100m, 1);

    /// <summary>
    /// Emits exactly <paramref name="days"/> points ending at Payment's as-of date. Days Payment did not
    /// report, and the success rate of days with no volume, are null rather than 0.
    /// </summary>
    public static IReadOnlyList<TrendPointDto> BuildTrendSeries(TransactionMetricsDto data, int days)
    {
        var byDate = new Dictionary<string, TrendPointSeedDto>(StringComparer.Ordinal);
        foreach (var point in data.Series)
            byDate[point.Date] = point;

        var count = Math.Max(days, 0);
        var end = data.AsOf.Date;
        return Enumerable.Range(0, count)
            .Select(i => end.AddDays(i - (count - 1)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Select(date => byDate.TryGetValue(date, out var p)
                ? new TrendPointDto(date, p.Volume, p.Volume == 0 ? null : ToPercent(p.SuccessRate))
                : new TrendPointDto(date, null, null))
            .ToList();
    }

    /// <summary>One Payment call shared by the overview and every trends range.</summary>
    private Task<OwnerReadResult<TransactionMetricsDto>> GetTransactionMetricsAsync(CancellationToken ct)
        => cache.GetOrCreateAsync(TransactionMetricsCacheKey, async entry =>
        {
            var result = await ownerMetrics.GetTransactionMetricsAsync(ct);
            entry.AbsoluteExpirationRelativeToNow =
                result.Status == "ok" && result.Data is not null ? CacheTtl : UnavailableCacheTtl;
            return result;
        })!;

    private async Task<(DashboardOverviewDto Overview, bool Degraded)> BuildOverviewAsync(bool canViewPayments, CancellationToken ct)
    {
        var paymentTask = canViewPayments
            ? GetTransactionMetricsAsync(ct)
            : Task.FromResult(OwnerReadResult<TransactionMetricsDto>.Unavailable());
        var providerTask = canViewPayments
            ? ownerMetrics.GetProviderMetricsAsync(ct)
            : Task.FromResult(OwnerReadResult<ProviderMetricsDto>.Unavailable());
        // Exceptions, risk and finance queues are read by the browser with the user's token:
        // Payment's /api/v1/admin endpoints reject the internal key this service sends.
        var merchantTask = ownerMetrics.GetMerchantCountsAsync(ct);

        await Task.WhenAll(paymentTask, providerTask, merchantTask);

        var workQueue = await LoadWorkQueueAsync(ct, merchantTask.Result.Data?.PendingApprovals);

        var now = DateTime.UtcNow;
        var pay = paymentTask.Result;
        var merch = merchantTask.Result;
        var providers = providerTask.Result;
        var openAlerts = workQueue.Data?.Links.FirstOrDefault(l => l.Path == "/alerts")?.Count ?? 0;

        var payData = pay.Status == "ok" ? pay.Data : null;
        var providerData = providers.Status == "ok" ? providers.Data : null;

        // Payment reports 0/0 when no payment reached success or failure today.
        var rateStatus = payData is null
            ? "unavailable"
            : payData.SuccessRate == 0 && payData.FailureRate == 0 ? "no_data" : "ok";

        var kpis = new List<KpiCardDto>
        {
            Card("volume", "Today volume", payData is null ? "unavailable" : "ok", true,
                payData is null ? null : FormatAmount(payData.TodayVolumeEtb), "ETB"),
            Card("successRate", "Success rate", rateStatus, true,
                rateStatus == "ok" ? FormatPercent(payData!.SuccessRate) : null, "%"),
            Card("failureRate", "Failure rate", rateStatus, true,
                rateStatus == "ok" ? FormatPercent(payData!.FailureRate) : null, "%"),
            Card("activeMerchants", "Active merchants", merch.Status, false, merch.Data?.ActiveMerchants.ToString()),
            Card("pendingApprovals", "Pending approvals", merch.Status, false, merch.Data?.PendingApprovals.ToString()),
            Card("pendingReviews", "Pending merchant reviews", merch.Status, false, merch.Data?.PendingReviews.ToString()),
            Card("openAlerts", "Open alerts", "ok", false, openAlerts.ToString()),
        };

        var providerHealth = MapProviderHealth(canViewPayments, providers);

        DashboardSection<IReadOnlyList<MethodShareDto>> methodMix;
        if (!canViewPayments)
            methodMix = DashboardSection<IReadOnlyList<MethodShareDto>>.Unavailable(now);
        else if (providerData is null)
            methodMix = DashboardSection<IReadOnlyList<MethodShareDto>>.Unavailable(providers.AsOf);
        else if (providerData.MethodMix.Count == 0)
            methodMix = DashboardSection<IReadOnlyList<MethodShareDto>>.NoData(providerData.AsOf);
        else
            methodMix = DashboardSection<IReadOnlyList<MethodShareDto>>.Ok(
                providerData.MethodMix.Select(m => new MethodShareDto(m.Name, ToPercent(m.Share))).ToList(),
                providerData.AsOf);

        DashboardSection<IReadOnlyList<RecentTransactionDto>> recent;
        if (!canViewPayments)
            recent = DashboardSection<IReadOnlyList<RecentTransactionDto>>.Unavailable(now);
        else if (payData is null)
            recent = DashboardSection<IReadOnlyList<RecentTransactionDto>>.Unavailable(pay.AsOf);
        else if (payData.Recent.Count == 0)
            recent = DashboardSection<IReadOnlyList<RecentTransactionDto>>.NoData(payData.AsOf);
        else
            recent = DashboardSection<IReadOnlyList<RecentTransactionDto>>.Ok(
                payData.Recent.Select(r => new RecentTransactionDto(r.Ref, r.Merchant, r.Method, r.Amount, r.Status, r.Time)).ToList(),
                payData.AsOf);

        var degraded = merch.Status != "ok"
            || (canViewPayments && (payData is null || providerData is null));

        return (new DashboardOverviewDto(now, kpis, providerHealth, methodMix, recent, workQueue), degraded);
    }

    private async Task<DashboardSection<IReadOnlyList<ProviderHealthDto>>> LoadProviderHealthAsync(
        bool canViewPayments,
        CancellationToken ct)
    {
        if (!canViewPayments)
            return DashboardSection<IReadOnlyList<ProviderHealthDto>>.Unavailable();
        return MapProviderHealth(true, await ownerMetrics.GetProviderMetricsAsync(ct));
    }

    private static DashboardSection<IReadOnlyList<ProviderHealthDto>> MapProviderHealth(
        bool canViewPayments,
        OwnerReadResult<ProviderMetricsDto> result)
    {
        if (!canViewPayments)
            return DashboardSection<IReadOnlyList<ProviderHealthDto>>.Unavailable();
        if (result.Status != "ok" || result.Data is null)
            return DashboardSection<IReadOnlyList<ProviderHealthDto>>.Unavailable(result.AsOf);
        var rows = result.Data.Providers
            .Select(p => new ProviderHealthDto(p.Name, p.Status, p.Tone, FormatLatency(p.LatencyMs)))
            .ToList();
        return rows.Count == 0
            ? DashboardSection<IReadOnlyList<ProviderHealthDto>>.NoData(result.Data.AsOf)
            : DashboardSection<IReadOnlyList<ProviderHealthDto>>.Ok(rows, result.Data.AsOf);
    }

    private async Task<DashboardSection<WorkQueueDto>> LoadWorkQueueAsync(CancellationToken ct, int? pendingApprovals = null)
    {
        var now = DateTime.UtcNow;
        var openAlerts = await db.OperationalAlerts.AsNoTracking().CountAsync(a => a.Status == "open", ct);
        var enabledFlags = await db.FeatureFlags.AsNoTracking().CountAsync(f => f.DefaultEnabled, ct);
        var activeWindows = await db.MaintenanceWindows.AsNoTracking()
            .CountAsync(w => w.StartsAtUtc <= now && w.EndsAtUtc >= now, ct);

        var pending = pendingApprovals ?? (await ownerMetrics.GetMerchantCountsAsync(ct)).Data?.PendingApprovals;

        var links = new List<WorkQueueLinkDto>
        {
            new("Operational alerts", "/alerts", openAlerts, "ok"),
            new("Feature flags", "/feature-flags", enabledFlags, "ok"),
            new("System settings", "/settings", null, "ok"),
            new("Maintenance windows", "/settings", activeWindows, activeWindows == 0 ? "no_data" : "ok"),
            new("Pending approvals", "/merchants/applications", pending, pending is null ? "unavailable" : pending == 0 ? "no_data" : "ok"),
        };

        return DashboardSection<WorkQueueDto>.Ok(new WorkQueueDto(links), now);
    }

    private static string FormatAmount(decimal value)
        => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string FormatPercent(decimal fraction)
        => ToPercent(fraction).ToString("0.0", CultureInfo.InvariantCulture);

    private static string? FormatLatency(string? latencyMs)
        => string.IsNullOrWhiteSpace(latencyMs) ? null
            : latencyMs.EndsWith("ms", StringComparison.OrdinalIgnoreCase) ? latencyMs
            : $"{latencyMs} ms";

    private static KpiCardDto Card(
        string key,
        string label,
        string status,
        bool paymentScoped,
        string? value = null,
        string? unit = null)
        => new(key, label, value, unit, null, null, status is "ok" or "no_data" ? status : "unavailable", paymentScoped);
}
