using System.Globalization;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;

namespace AllTech.Payments.Implementation.Services;

public class OwnerMetricsService : IOwnerMetricsService
{
    private const string Source = "payment";
    private const int TrendDays = 7;
    private const int RecentCount = 10;
    private const int MixWindowDays = 30;

    // Terminal intent statuses, as documented on the legacy PaymentIntent model.
    private static readonly string[] SuccessStatuses = ["succeeded", "captured", "settled", "refunded", "partially_refunded"];
    private static readonly string[] FailureStatuses = ["failed", "canceled", "expired"];

    private readonly PaymentDbContext _dbContext;

    public OwnerMetricsService(PaymentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<TransactionMetricsDto> GetTransactionMetricsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var todayStart = now.Date;
        var trendStart = todayStart.AddDays(-(TrendDays - 1));

        var todayRows = await _dbContext.PaymentIntents
            .AsNoTracking()
            .Where(i => i.CreatedAtUtc >= todayStart && i.Currency == "ETB")
            .GroupBy(i => i.Status)
            .Select(g => new { Status = g.Key, Count = g.Count(), Amount = g.Sum(i => i.Amount) })
            .ToListAsync(cancellationToken);

        var todayVolumeMinor = todayRows.Sum(r => r.Amount);
        var todaySuccess = todayRows.Where(r => SuccessStatuses.Contains(r.Status)).Sum(r => r.Count);
        var todayFailure = todayRows.Where(r => FailureStatuses.Contains(r.Status)).Sum(r => r.Count);

        var trendRows = await _dbContext.PaymentIntents
            .AsNoTracking()
            .Where(i => i.CreatedAtUtc >= trendStart && i.Currency == "ETB")
            .GroupBy(i => i.CreatedAtUtc.Date)
            .Select(g => new
            {
                Day = g.Key,
                Amount = g.Sum(i => i.Amount),
                Success = g.Count(i => SuccessStatuses.Contains(i.Status)),
                Terminal = g.Count(i => SuccessStatuses.Contains(i.Status) || FailureStatuses.Contains(i.Status))
            })
            .ToListAsync(cancellationToken);

        var series = Enumerable.Range(0, TrendDays)
            .Select(offset => trendStart.AddDays(offset))
            .Select(day =>
            {
                var row = trendRows.FirstOrDefault(r => r.Day == day);
                return new TrendPointSeedDto(
                    day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    ToMajor(row?.Amount ?? 0),
                    Ratio(row?.Success ?? 0, row?.Terminal ?? 0));
            })
            .ToList();

        var recent = await _dbContext.PaymentIntents
            .AsNoTracking()
            .OrderByDescending(i => i.CreatedAtUtc)
            .Take(RecentCount)
            .Select(i => new
            {
                i.Id,
                i.MerchantId,
                i.MerchantOrderId,
                i.Amount,
                i.Currency,
                i.Status,
                i.PreferredProvider,
                i.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        return new TransactionMetricsDto(
            now,
            Source,
            ToMajor(todayVolumeMinor),
            Ratio(todaySuccess, todaySuccess + todayFailure),
            Ratio(todayFailure, todaySuccess + todayFailure),
            recent.Select(r => new RecentTxnSeedDto(
                    Ref: r.MerchantOrderId ?? r.Id.ToString()[..8].ToUpperInvariant(),
                    Merchant: r.MerchantId.ToString()[..8],
                    Method: r.PreferredProvider ?? "—",
                    Amount: $"{ToMajor(r.Amount).ToString("0.00", CultureInfo.InvariantCulture)} {r.Currency}",
                    Status: r.Status,
                    Time: r.CreatedAtUtc.ToString("HH:mm", CultureInfo.InvariantCulture)))
                .ToList(),
            series);
    }

    public async Task<ProviderMetricsDto> GetProviderMetricsAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var integrations = await _dbContext.ProviderIntegrations
            .AsNoTracking()
            .OrderBy(p => p.DisplayName)
            .Select(p => new { p.Id, p.DisplayName, p.Status })
            .ToListAsync(cancellationToken);

        var providers = new List<ProviderHealthSeedDto>();
        foreach (var integration in integrations)
        {
            var latencyMs = await _dbContext.ProviderHealthChecks
                .AsNoTracking()
                .Where(h => h.ProviderIntegrationId == integration.Id)
                .OrderByDescending(h => h.LastCheckedAtUtc)
                .Select(h => h.ResponseTimeMs)
                .FirstOrDefaultAsync(cancellationToken);

            providers.Add(new ProviderHealthSeedDto(
                integration.DisplayName,
                integration.Status.ToString(),
                ToneFor(integration.Status.ToString()),
                latencyMs?.ToString(CultureInfo.InvariantCulture)));
        }

        var mixSince = now.Date.AddDays(-(MixWindowDays - 1));
        var attemptCounts = await _dbContext.PaymentAttempts
            .AsNoTracking()
            .Where(a => a.CreatedAtUtc >= mixSince)
            .GroupBy(a => a.ProviderCode)
            .Select(g => new { Provider = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var totalAttempts = attemptCounts.Sum(c => c.Count);
        var methodMix = attemptCounts
            .OrderByDescending(c => c.Count)
            .Select(c => new MethodMixSeedDto(c.Provider ?? "unknown", Ratio(c.Count, totalAttempts)))
            .ToList();

        return new ProviderMetricsDto(now, Source, providers, methodMix);
    }

    public async Task<FraudCountsDto> GetFraudCountsAsync(CancellationToken cancellationToken = default)
    {
        // No code writes sanctions screenings yet, so this count is 0 until a screening flow exists.
        // "clear" is the only result treated as not a flag.
        var openFlags = await _dbContext.SanctionsScreenings
            .AsNoTracking()
            .CountAsync(s => s.ReviewedAt == null && s.Result != "clear", cancellationToken);

        return new FraudCountsDto(DateTime.UtcNow, "sanctions_screenings", openFlags);
    }

    public async Task<AdminMetricCountDto> GetRefundMetricsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.Transactions.AsNoTracking().Where(t => t.Type == "refund").ToListAsync(cancellationToken);
        return new AdminMetricCountDto(DateTime.UtcNow, "refunds", rows.Count, rows.Sum(r => r.Amount), rows.FirstOrDefault()?.Currency ?? "ETB");
    }

    public async Task<AdminMetricCountDto> GetPayoutMetricsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.Payouts.AsNoTracking().ToListAsync(cancellationToken);
        return new AdminMetricCountDto(DateTime.UtcNow, "payouts", rows.Count, rows.Sum(r => r.Amount), rows.FirstOrDefault()?.Currency ?? "ETB");
    }

    public async Task<AdminMetricCountDto> GetSettlementMetricsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.SettlementBatches.AsNoTracking().ToListAsync(cancellationToken);
        return new AdminMetricCountDto(DateTime.UtcNow, "settlements", rows.Count, rows.Sum(r => r.NetAmountMinorUnits), rows.FirstOrDefault()?.Currency ?? "ETB");
    }

    public async Task<AdminMetricCountDto> GetReconciliationMetricsAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _dbContext.ReconciliationStatements.AsNoTracking().ToListAsync(cancellationToken);
        return new AdminMetricCountDto(DateTime.UtcNow, "reconciliation", rows.Count, rows.Sum(r => r.TotalAmountClaimed), rows.FirstOrDefault()?.Currency ?? "ETB");
    }

    public async Task<AdminMetricCountDto> GetLedgerMetricsAsync(CancellationToken cancellationToken = default)
    {
        var count = await _dbContext.LedgerEntries.AsNoTracking().CountAsync(cancellationToken);
        var amount = await _dbContext.LedgerEntries.AsNoTracking().SumAsync(e => (long?)e.Amount, cancellationToken) ?? 0;
        return new AdminMetricCountDto(DateTime.UtcNow, "ledger", count, amount, "ETB");
    }

    public async Task<AdminMetricCountDto> GetExceptionMetricsAsync(CancellationToken cancellationToken = default)
    {
        var openRecon = await _dbContext.ReconciliationItems.AsNoTracking()
            .CountAsync(i => i.ExceptionStatus != null && i.ExceptionStatus != "resolved", cancellationToken);
        var heldPayouts = await _dbContext.Payouts.AsNoTracking()
            .CountAsync(p => p.RequiresComplianceHold || p.Status == "in_transit", cancellationToken);
        return new AdminMetricCountDto(DateTime.UtcNow, "exceptions", openRecon + heldPayouts, 0, "ETB");
    }

    private static decimal ToMajor(long minorUnits) => minorUnits / 100m;

    private static decimal Ratio(long part, long whole) =>
        whole == 0 ? 0m : Math.Round((decimal)part / whole, 4);

    private static string ToneFor(string status) => status switch
    {
        "Active" => "good",
        "Degraded" => "warn",
        "Error" => "bad",
        _ => "muted"
    };
}
