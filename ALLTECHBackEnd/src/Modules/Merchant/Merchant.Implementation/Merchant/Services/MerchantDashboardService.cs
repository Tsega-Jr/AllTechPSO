using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Services;

/// <summary>
/// Builds the merchant business-at-a-glance dashboard from live Payment module data.
/// Nothing on this dashboard is padded with placeholder amounts: if the Payment module cannot
/// answer, the request fails with a Payment error instead of reporting an invented figure.
/// </summary>
public class MerchantDashboardService(
    MerchantDbContext dbContext,
    IPaymentApiClient paymentApiClient,
    IMemoryCache cache) : IMerchantDashboardService
{
    public Task<MerchantDashboardResponse> GetDashboardAsync(Guid tenantUserId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"merchant:dashboard:{tenantUserId}";
        return cache.GetOrCreateAsync(cacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);

            // Tenant isolation: resolve merchant associated with this user
            var merchantUser = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(u => u.UserId == tenantUserId && u.MerchantId.HasValue)
                .OrderByDescending(u => u.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (merchantUser?.MerchantId is not { } merchantId)
            {
                throw new DomainException(404, "merchant.not_found", "No merchant profile found for the current user.");
            }

            // Fraud and webhook alerts are deferred for future implementation; report none, never invented ones.
            var alerts = new List<MerchantAlertDto>();

            var nowUtc = DateTime.UtcNow;
            var todayUtc = nowUtc.Date;

            // 1. Live ledger balance
            var ledger = await paymentApiClient.GetMerchantBalanceAsync(merchantId, "ETB", cancellationToken);
            var currency = ledger.Currency;

            // 2. Today's financial summary
            var summary = await paymentApiClient.GetMerchantFinancialSummaryAsync(merchantId, todayUtc, nowUtc, cancellationToken)
                ?? throw new DomainException(502, "payment.invalid_response", "Payment service returned no financial summary for today.");

            // 3. Pending settlement
            var settlement = await paymentApiClient.CalculateSettlementAsync(merchantId, null, currency, cancellationToken);

            // 4. Latest ledger activity
            var entries = await paymentApiClient.GetMerchantEntriesAsync(merchantId, 10, cancellationToken);

            var salesVal = summary.GrossProcessedVolume / 100m;
            var completedSalesCount = summary.SuccessfulCount;
            var totalAttemptsCount = summary.TotalTransactionsCount;
            var pendingVal = settlement.TotalPayoutsPending / 100m;
            var balanceVal = ledger.AvailableBalance / 100m;

            decimal? successRateVal = totalAttemptsCount > 0
                ? Math.Round((decimal)summary.SuccessfulCount / totalAttemptsCount * 100m, 1)
                : null;

            var latestTransactions = entries.Select(e => new MerchantRecentTransactionDto(
                Ref: e.TransactionId.HasValue
                    ? $"TXN-{e.TransactionId.Value.ToString()[..8].ToUpperInvariant()}"
                    : $"LDG-{e.Id.ToString()[..8].ToUpperInvariant()}",
                // The ledger entry carries no customer name; fall back to the recorded description only.
                Customer: e.Description ?? "Not provided",
                Method: NormalizeMethod(e.EntryType),
                Amount: e.Amount / 100m,
                FormattedAmount: (e.Amount / 100m).ToString("N2"),
                // Ledger entries have no payment status, so the entry type is reported as recorded.
                Status: e.EntryType.ToUpperInvariant(),
                Time: e.CreatedAtUtc.ToString("hh:mm tt"),
                RailKey: ResolveRailKey(e.EntryType)
            )).ToList();

            var trends7Days = await BuildTrendAsync(merchantId, nowUtc, days: 7, cancellationToken);
            var trends30Days = await BuildTrendAsync(merchantId, nowUtc, days: 28, cancellationToken);

            var salesHint = completedSalesCount == 1 ? "1 completed sale today" : $"{completedSalesCount} completed sales today";
            var rateHint = totalAttemptsCount > 0 ? $"{completedSalesCount} of {totalAttemptsCount} succeeded" : "No payment attempts today";
            var rateDelta = totalAttemptsCount > 0 ? $"{totalAttemptsCount} attempts" : null;
            var rateFormatted = successRateVal.HasValue ? $"{successRateVal.Value}%" : "—";
            var rateStatus = successRateVal switch
            {
                null => "No data",
                >= 90m => "Optimal",
                >= 70m => "Fair",
                _ => "At risk"
            };

            var todaysSales = new MerchantDashboardCardDto(
                Key: "todays_sales",
                Label: "Today's Sales",
                Value: salesVal,
                FormattedValue: salesVal.ToString("N2"),
                Currency: currency,
                Delta: "Today",
                Positive: salesVal >= 0,
                Status: "Active",
                Hint: salesHint
            );

            var successRate = new MerchantDashboardCardDto(
                Key: "success_rate",
                Label: "Success Rate",
                Value: successRateVal ?? 0m,
                FormattedValue: rateFormatted,
                Currency: "%",
                Delta: rateDelta,
                Positive: successRateVal.HasValue ? successRateVal >= 90m : null,
                Status: rateStatus,
                Hint: rateHint
            );

            var pending = new MerchantDashboardCardDto(
                Key: "pending",
                Label: "Pending Settlement",
                Value: pendingVal,
                FormattedValue: pendingVal.ToString("N2"),
                Currency: currency,
                Delta: null,
                Positive: pendingVal >= 0,
                Status: "Pending",
                Hint: null
            );

            var balance = new MerchantDashboardCardDto(
                Key: "balance",
                Label: "Available Balance",
                Value: balanceVal,
                FormattedValue: balanceVal.ToString("N2"),
                Currency: currency,
                Delta: null,
                Positive: balanceVal >= 0,
                Status: "Available",
                Hint: null
            );

            return new MerchantDashboardResponse(
                TodaysSales: todaysSales,
                SuccessRate: successRate,
                Pending: pending,
                Balance: balance,
                Trends7Days: trends7Days,
                Trends30Days: trends30Days,
                LatestTransactions: latestTransactions,
                Alerts: alerts,
                FraudAlertCount: alerts.Count,
                AsOf: nowUtc
            );
        })!;
    }

    /// <summary>
    /// Builds one real point per period bucket from the Payment financial summary API. Buckets with
    /// no payment attempts are omitted rather than filled with a placeholder volume or success rate.
    /// </summary>
    private async Task<IReadOnlyList<MerchantTrendPointDto>> BuildTrendAsync(
        Guid merchantId,
        DateTime nowUtc,
        int days,
        CancellationToken cancellationToken)
    {
        var bucketDays = days == 7 ? 1 : 7;
        var bucketCount = days / bucketDays;

        var buckets = Enumerable.Range(0, bucketCount)
            .Select(index =>
            {
                var end = nowUtc.Date.AddDays(1 - (bucketCount - 1 - index) * bucketDays);
                var start = end.AddDays(-bucketDays);
                var label = bucketDays == 1 ? start.ToString("ddd") : $"Week {index + 1}";
                return (Start: start, End: end > nowUtc ? nowUtc : end, Label: label);
            })
            .ToList();

        var summaries = await Task.WhenAll(buckets.Select(b =>
            paymentApiClient.GetMerchantFinancialSummaryAsync(merchantId, b.Start, b.End, cancellationToken)));

        var points = new List<MerchantTrendPointDto>();
        for (var i = 0; i < buckets.Count; i++)
        {
            var summary = summaries[i];
            if (summary is null || summary.TotalTransactionsCount == 0)
            {
                continue;
            }

            var rate = Math.Round((decimal)summary.SuccessfulCount / summary.TotalTransactionsCount * 100m, 1);
            points.Add(new MerchantTrendPointDto(buckets[i].Label, summary.GrossProcessedVolume / 100m, rate));
        }

        return points;
    }

    private static string NormalizeMethod(string entryType)
    {
        if (string.IsNullOrWhiteSpace(entryType)) return "Payment";
        var lower = entryType.ToLowerInvariant();
        if (lower.Contains("telebirr")) return "Telebirr";
        if (lower.Contains("cbe")) return "CBE Birr";
        if (lower.Contains("mpesa")) return "M-PESA";
        if (lower.Contains("bank")) return "Bank transfer";
        return char.ToUpperInvariant(entryType[0]) + entryType[1..];
    }

    private static string ResolveRailKey(string entryType)
    {
        var lower = (entryType ?? string.Empty).ToLowerInvariant();
        if (lower.Contains("telebirr")) return "telebirr";
        if (lower.Contains("mpesa")) return "mpesa";
        if (lower.Contains("cbe")) return "cbe";
        return "bank";
    }
}
