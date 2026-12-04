using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Services.Settlement;

/// <summary>
/// Core settlement logic. Queries unsettled successful payment attempts,
/// groups them by merchant, calculates fees, and creates settlement batches.
///
/// Fee calculation uses a flat percentage for this sprint (configurable via
/// appsettings). The FeeCalculator integration (Yididiya) will replace this
/// with the full rules engine in the next phase.
///
/// Owner: Rehimet Ahimed (Tk 2–13)
/// Tables: payment.payment_attempts, payment.settlement_batches, payment.settlement_batch_items
/// </summary>
public class SettlementBatchService
{
    private readonly PaymentDbContext _db;
    private readonly ILogger<SettlementBatchService> _logger;

    /// <summary>Flat platform fee in basis points (100 = 1%). Configurable later via FeeCalculator.</summary>
    private const int DefaultFeeBps = 150; // 1.50%

    public SettlementBatchService(
        PaymentDbContext db,
        ILogger<SettlementBatchService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <summary>
    /// Runs settlement for all merchants with unsettled successful payments
    /// within the specified time window.
    /// </summary>
    public async Task<IReadOnlyList<SettlementBatchDto>> RunSettlementAsync(
        DateTime periodStartUtc,
        DateTime periodEndUtc,
        CancellationToken cancellationToken = default)
    {
        _logger.LogInformation(
            "Starting settlement run for {Start} to {End}",
            periodStartUtc, periodEndUtc);

        // Find all unsettled successful attempts in the window
        var unsettledAttempts = await _db.PaymentAttempts
            .Include(a => a.PaymentIntent)
            .Where(a => !a.IsSettled
                     && (a.Status == "succeeded" || a.Status == "Success")
                     && a.CompletedAtUtc >= periodStartUtc
                     && a.CompletedAtUtc < periodEndUtc)
            .ToListAsync(cancellationToken);

        if (unsettledAttempts.Count == 0)
        {
            _logger.LogInformation("No unsettled attempts found for the period.");
            return Array.Empty<SettlementBatchDto>();
        }

        // Group by merchant
        var merchantGroups = unsettledAttempts
            .GroupBy(a => a.PaymentIntent?.MerchantId ?? Guid.Empty)
            .Where(g => g.Key != Guid.Empty)
            .ToList();

        var results = new List<SettlementBatchDto>();

        foreach (var group in merchantGroups)
        {
            var merchantId = group.Key;
            var attempts = group.ToList();

            var grossAmount = attempts.Sum(a => a.AmountMinorUnits);
            var feeAmount = CalculateFee(grossAmount);
            var netAmount = grossAmount - feeAmount;

            var batch = new SettlementBatch
            {
                MerchantId = merchantId,
                BatchReference = $"SETTLE-{DateTime.UtcNow:yyyyMMdd}-{Guid.NewGuid():N}"[..32],
                PeriodStartUtc = periodStartUtc,
                PeriodEndUtc = periodEndUtc,
                GrossAmountMinorUnits = grossAmount,
                FeeAmountMinorUnits = feeAmount,
                NetAmountMinorUnits = netAmount,
                Currency = "ETB",
                Status = SettlementBatchStatus.Calculated,
                ItemCount = attempts.Count
            };

            // Create batch items and mark attempts as settled
            foreach (var attempt in attempts)
            {
                var itemFee = CalculateFee(attempt.AmountMinorUnits);
                batch.Items.Add(new SettlementBatchItem
                {
                    PaymentAttemptId = attempt.Id,
                    AmountMinorUnits = attempt.AmountMinorUnits,
                    FeeAmountMinorUnits = itemFee,
                    Currency = attempt.Currency
                });

                attempt.IsSettled = true;
            }

            _db.SettlementBatches.Add(batch);

            results.Add(new SettlementBatchDto
            {
                Id = batch.Id,
                MerchantId = merchantId,
                BatchReference = batch.BatchReference,
                PeriodStartUtc = periodStartUtc,
                PeriodEndUtc = periodEndUtc,
                GrossAmountMinorUnits = grossAmount,
                FeeAmountMinorUnits = feeAmount,
                NetAmountMinorUnits = netAmount,
                Currency = batch.Currency,
                ItemCount = attempts.Count,
                CreatedAtUtc = batch.CreatedAtUtc
            });

            _logger.LogInformation(
                "Settlement batch {Ref} for merchant {Merchant}: {Count} items, gross={Gross}, fee={Fee}, net={Net}",
                batch.BatchReference, merchantId, attempts.Count, grossAmount, feeAmount, netAmount);
        }

        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Settlement run complete: {BatchCount} batches created for {AttemptCount} attempts",
            results.Count, unsettledAttempts.Count);

        return results;
    }

    /// <summary>
    /// Flat fee calculation. Will be replaced by Yididiya's FeeCalculator rules engine.
    /// </summary>
    private static long CalculateFee(long grossMinorUnits)
    {
        return (long)Math.Ceiling(grossMinorUnits * DefaultFeeBps / 10_000.0);
    }
}
