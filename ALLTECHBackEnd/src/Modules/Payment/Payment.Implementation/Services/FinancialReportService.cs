using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class FinancialReportService : IFinancialReportService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ILedgerService _ledgerService;
    private readonly ILogger<FinancialReportService> _logger;
    private readonly IEnvironmentContext? _environmentContext;

    public FinancialReportService(
        PaymentDbContext dbContext,
        ILedgerService ledgerService,
        ILogger<FinancialReportService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _dbContext = dbContext;
        _ledgerService = ledgerService;
        _logger = logger;
        _environmentContext = environmentContext;
    }

    // Reports are scoped to one environment; no request context resolves to Live.
    private bool CurrentIsSandbox => _environmentContext?.IsSandbox == true;

    public async Task<MerchantFinancialSummaryDto> GetMerchantFinancialSummaryAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        var start = fromUtc ?? DateTime.UtcNow.AddMonths(-1);
        var end = toUtc ?? DateTime.UtcNow;

        var transactions = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.MerchantId == merchantId && t.IsSandbox == CurrentIsSandbox
                        && t.CreatedAtUtc >= start && t.CreatedAtUtc <= end)
            .ToListAsync(cancellationToken);

        var balance = await _ledgerService.GetMerchantBalanceAsync(merchantId, "ETB", cancellationToken);

        var charges = transactions.Where(t => t.Type == "charge").ToList();
        var refunds = transactions.Where(t => t.Type == "refund").ToList();

        var grossVolume = charges.Where(c => c.Status == "succeeded").Sum(c => c.Amount);
        var totalFees = charges.Where(c => c.Status == "succeeded").Sum(c => c.FeeAmount);
        var totalRefunded = refunds.Where(r => r.Status == "succeeded").Sum(r => r.Amount);
        var netSettled = grossVolume - totalFees;

        var providerBreakdown = BuildProviderBreakdown(charges, grossVolume);

        return new MerchantFinancialSummaryDto(
            merchantId,
            grossVolume,
            totalFees,
            netSettled,
            totalRefunded,
            balance.AvailableBalance,
            charges.Count,
            charges.Count(c => c.Status == "succeeded"),
            charges.Count(c => c.Status == "failed"),
            refunds.Count,
            "ETB",
            start,
            end,
            providerBreakdown);
    }

    public async Task<IReadOnlyList<ProviderVolumeDto>> GetProviderVolumeBreakdownAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        var start = fromUtc ?? DateTime.UtcNow.AddMonths(-1);
        var end = toUtc ?? DateTime.UtcNow;

        var charges = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.MerchantId == merchantId && t.Type == "charge" && t.IsSandbox == CurrentIsSandbox &&
                        t.CreatedAtUtc >= start && t.CreatedAtUtc <= end)
            .ToListAsync(cancellationToken);

        var grossVolume = charges.Where(c => c.Status == "succeeded").Sum(c => c.Amount);
        return BuildProviderBreakdown(charges, grossVolume);
    }

    private static IReadOnlyList<ProviderVolumeDto> BuildProviderBreakdown(
        List<Transaction> charges, long totalGrossVolume)
    {
        var succeeded = charges.Where(c => c.Status == "succeeded").ToList();
        if (succeeded.Count == 0) return [];

        var groups = succeeded.GroupBy(c => ExtractProviderCode(c.Metadata));

        return groups.Select(g =>
        {
            var volume = g.Sum(x => x.Amount);
            var fees = g.Sum(x => x.FeeAmount);
            var share = totalGrossVolume > 0 ? (double)volume / totalGrossVolume * 100.0 : 0.0;

            return new ProviderVolumeDto(
                g.Key,
                volume,
                fees,
                g.Count(),
                Math.Round(share, 2));
        }).OrderByDescending(p => p.Volume).ToList();
    }

    private static string ExtractProviderCode(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return "WALLET";

        try
        {
            var node = JsonNode.Parse(metadataJson);
            if (node is JsonObject obj && obj.TryGetPropertyValue("PreferredProvider", out var val) && val != null)
            {
                var code = val.ToString().Trim().ToUpperInvariant();
                return string.IsNullOrWhiteSpace(code) ? "WALLET" : code;
            }
        }
        catch
        {
            // Default on json parse error
        }

        return "WALLET";
    }
}
