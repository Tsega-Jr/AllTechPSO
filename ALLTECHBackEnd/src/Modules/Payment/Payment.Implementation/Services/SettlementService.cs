using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class SettlementService : ISettlementService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ILedgerService _ledgerService;
    private readonly ILogger<SettlementService> _logger;
    private readonly IEnvironmentContext? _environmentContext;

    public SettlementService(
        PaymentDbContext dbContext,
        ILedgerService ledgerService,
        ILogger<SettlementService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _dbContext = dbContext;
        _ledgerService = ledgerService;
        _logger = logger;
        _environmentContext = environmentContext;
    }

    // Background settlement runs without a request, so it resolves to Live.
    private bool CurrentIsSandbox => _environmentContext?.IsSandbox == true;

    public async Task<SettlementCalculationResultDto> CalculateSettlementAsync(
        SettlementCalculationRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var cutoff = request.CutoffTimeUtc ?? DateTime.UtcNow;
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "ETB" : request.Currency.ToUpperInvariant();

        var charges = await QueryChargeMetricsAsync(request.MerchantId, currency, cutoff, cancellationToken);
        var refunds = await QueryRefundMetricsAsync(request.MerchantId, currency, cutoff, cancellationToken);
        var payouts = await QueryPayoutMetricsAsync(request.MerchantId, currency, cutoff, cancellationToken);

        var ledgerBalance = await _ledgerService.GetMerchantBalanceAsync(request.MerchantId, currency, cancellationToken);
        var netCalculated = charges.Gross - charges.Fees - refunds.TotalRefunds - payouts.Disbursed - payouts.Pending;
        var settleableBalance = Math.Max(0, netCalculated);

        _logger.LogInformation("Calculated settlement for merchant {MerchantId}: Gross {Gross}, Fees {Fees}, Settleable {Settleable}",
            request.MerchantId, charges.Gross, charges.Fees, settleableBalance);

        return new SettlementCalculationResultDto(
            request.MerchantId,
            currency,
            cutoff,
            charges.Gross,
            charges.Fees,
            refunds.TotalRefunds,
            payouts.Disbursed,
            payouts.Pending,
            settleableBalance,
            ledgerBalance.AvailableBalance,
            charges.Count,
            refunds.Count,
            payouts.Count);
    }

    private async Task<(long Gross, long Fees, int Count)> QueryChargeMetricsAsync(
        Guid merchantId, string currency, DateTime cutoff, CancellationToken ct)
    {
        var txs = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.MerchantId == merchantId
                     && t.Currency == currency
                     && t.Type == "charge"
                     && t.Status == "succeeded"
                     && t.IsSandbox == CurrentIsSandbox
                     && t.CreatedAtUtc <= cutoff)
            .ToListAsync(ct);

        return (txs.Sum(t => t.Amount), txs.Sum(t => t.FeeAmount), txs.Count);
    }

    private async Task<(long TotalRefunds, int Count)> QueryRefundMetricsAsync(
        Guid merchantId, string currency, DateTime cutoff, CancellationToken ct)
    {
        var txs = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.MerchantId == merchantId
                     && t.Currency == currency
                     && t.Type == "refund"
                     && t.Status == "succeeded"
                     && t.IsSandbox == CurrentIsSandbox
                     && t.CreatedAtUtc <= cutoff)
            .ToListAsync(ct);

        return (txs.Sum(t => t.Amount), txs.Count);
    }

    private async Task<(long Disbursed, long Pending, int Count)> QueryPayoutMetricsAsync(
        Guid merchantId, string currency, DateTime cutoff, CancellationToken ct)
    {
        var payouts = await _dbContext.Payouts
            .AsNoTracking()
            .Where(p => p.MerchantId == merchantId
                     && p.Currency == currency
                     && p.IsSandbox == CurrentIsSandbox
                     && p.CreatedAtUtc <= cutoff)
            .ToListAsync(ct);

        long disbursed = payouts.Where(p => p.Status == "paid").Sum(p => p.Amount);
        long pending = payouts.Where(p => p.Status == "pending" || p.Status == "pending_approval" || p.Status == "in_transit").Sum(p => p.Amount);

        return (disbursed, pending, payouts.Count);
    }

    public async Task<PagedResult<SettlementBatchDto>> GetMerchantBatchesAsync(
        Guid merchantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _dbContext.SettlementBatches
            .AsNoTracking()
            .Where(b => b.MerchantId == merchantId && b.IsSandbox == CurrentIsSandbox);

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        var batches = await query
            .OrderByDescending(b => b.PeriodStartUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = batches.Select(b => new SettlementBatchDto
        {
            Id = b.Id,
            MerchantId = b.MerchantId,
            BatchReference = b.BatchReference,
            PeriodStartUtc = b.PeriodStartUtc,
            PeriodEndUtc = b.PeriodEndUtc,
            GrossAmountMinorUnits = b.GrossAmountMinorUnits,
            FeeAmountMinorUnits = b.FeeAmountMinorUnits,
            NetAmountMinorUnits = b.NetAmountMinorUnits,
            Currency = b.Currency,
            ItemCount = b.ItemCount,
            CreatedAtUtc = b.CreatedAtUtc
        }).ToList();

        return new PagedResult<SettlementBatchDto>(page, pageSize, totalCount, totalPages, items);
    }
}
