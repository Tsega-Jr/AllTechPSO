using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Services;

/// <summary>
/// Implements domain refund policy and fraud velocity controls (MER-02-T05).
/// </summary>
public class RefundPolicyService : IRefundPolicyService
{
    private const int MaxRefundWindowDays = 90;
    private const int MaxRefundsPerVelocityWindow = 10;
    private static readonly TimeSpan VelocityWindow = TimeSpan.FromMinutes(10);

    private readonly IPaymentApiClient _paymentApiClient;
    private readonly IMemoryCache _memoryCache;
    private readonly ILogger<RefundPolicyService> _logger;

    public RefundPolicyService(
        IPaymentApiClient paymentApiClient,
        IMemoryCache memoryCache,
        ILogger<RefundPolicyService> logger)
    {
        _paymentApiClient = paymentApiClient;
        _memoryCache = memoryCache;
        _logger = logger;
    }

    public async Task<RefundEligibilityResultDto> EvaluateEligibilityAsync(
        Guid merchantId,
        string transactionRefOrId,
        long refundAmountMinorUnits,
        CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(transactionRefOrId))
        {
            errors.Add("Transaction identifier or reference is required.");
            return new RefundEligibilityResultDto(false, false, "Missing Transaction", false, "Unknown Window", 0, false, "Unknown Balance", 0, errors);
        }

        if (refundAmountMinorUnits <= 0)
        {
            errors.Add("Refund amount must be greater than zero.");
        }

        // 1. Resolve Transaction / Intent
        Guid intentId = Guid.Empty;
        PaymentIntentLookupDto? intent = null;

        if (Guid.TryParse(transactionRefOrId.Trim(), out var parsedGuid))
        {
            intentId = parsedGuid;
            intent = await _paymentApiClient.GetPaymentIntentAsync(intentId, cancellationToken);
        }

        // If intent not found via direct ID, check ledger entries to map transaction ref
        if (intent == null)
        {
            var entries = await _paymentApiClient.GetMerchantEntriesAsync(merchantId, limit: 100, cancellationToken);
            var matchingEntry = entries.FirstOrDefault(e =>
                e.TransactionId.HasValue &&
                (e.TransactionId.Value.ToString().Equals(transactionRefOrId, StringComparison.OrdinalIgnoreCase) ||
                 $"TXN-{e.TransactionId.Value.ToString()[..8]}".Equals(transactionRefOrId, StringComparison.OrdinalIgnoreCase) ||
                 e.Id.ToString().Equals(transactionRefOrId, StringComparison.OrdinalIgnoreCase)));

            if (matchingEntry?.TransactionId.HasValue == true)
            {
                intentId = matchingEntry.TransactionId.Value;
                intent = await _paymentApiClient.GetPaymentIntentAsync(intentId, cancellationToken);
            }
        }

        // A refund can only be evaluated against a transaction that actually exists in the Payment module.
        if (intent == null)
        {
            _logger.LogWarning("Payment intent '{Ref}' was not found for merchant {MerchantId}. Refund is not eligible.", transactionRefOrId, merchantId);
            errors.Add($"Transaction '{transactionRefOrId}' was not found.");
            return new RefundEligibilityResultDto(
                IsEligible: false,
                IsPaid: false,
                PaidLabel: "Unknown Transaction",
                IsInsideWindow: false,
                WindowLabel: "Unknown Window",
                DaysRemaining: 0,
                IsAmountWithinBalance: false,
                BalanceLabel: "Unknown Balance",
                MaxRefundableAmountMinorUnits: 0,
                Errors: errors);
        }

        // 2. Rule 1: Paid Status Check
        var statusNorm = (intent.Status ?? string.Empty).ToLowerInvariant();
        var isPaid = statusNorm is "succeeded" or "captured" or "partially_refunded";
        var paidLabel = isPaid ? "Paid & Captured" : $"Ineligible ({intent.Status})";
        if (!isPaid)
        {
            errors.Add($"Payment has status '{intent.Status}'. Only SUCCEEDED/CAPTURED transactions can be refunded.");
        }

        // 3. Rule 2: Inside 90-Day Window Check
        var age = DateTime.UtcNow - intent.CreatedAtUtc;
        var ageDays = (int)Math.Floor(age.TotalDays);
        var isInsideWindow = ageDays <= MaxRefundWindowDays;
        var daysRemaining = Math.Max(0, MaxRefundWindowDays - ageDays);
        var windowLabel = isInsideWindow
            ? $"Inside Window ({daysRemaining} days remaining)"
            : $"Expired ({ageDays} days ago, exceeds {MaxRefundWindowDays}-day policy)";

        if (!isInsideWindow)
        {
            errors.Add($"Transaction is {ageDays} days old, exceeding the maximum {MaxRefundWindowDays}-day refund window.");
        }

        // 4. Rule 3: Amount Within Balance Check
        var existingRefunds = await _paymentApiClient.GetRefundsForIntentAsync(intent.Id, cancellationToken);
        var alreadyRefunded = existingRefunds.Where(r => !r.Status.Equals("failed", StringComparison.OrdinalIgnoreCase)).Sum(r => r.Amount);
        var maxRefundable = Math.Max(0, intent.AmountMinorUnits - alreadyRefunded);
        var isAmountWithinBalance = refundAmountMinorUnits > 0 && refundAmountMinorUnits <= maxRefundable;
        var balanceLabel = $"Max Refundable: ETB {maxRefundable / 100.0:F2}";

        if (refundAmountMinorUnits > maxRefundable)
        {
            errors.Add($"Requested refund of ETB {refundAmountMinorUnits / 100.0:F2} exceeds remaining refundable balance of ETB {maxRefundable / 100.0:F2}.");
        }

        // Also check overall merchant available ledger balance
        try
        {
            var merchantBalance = await _paymentApiClient.GetMerchantBalanceAsync(merchantId, intent.Currency, cancellationToken);
            if (merchantBalance != null && merchantBalance.AvailableBalance < refundAmountMinorUnits)
            {
                errors.Add($"Merchant available ledger balance (ETB {merchantBalance.AvailableBalance / 100.0:F2}) is insufficient to cover this refund.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to verify merchant balance for refund eligibility check.");
        }

        var isEligible = isPaid && isInsideWindow && isAmountWithinBalance && errors.Count == 0;

        return new RefundEligibilityResultDto(
            IsEligible: isEligible,
            IsPaid: isPaid,
            PaidLabel: paidLabel,
            IsInsideWindow: isInsideWindow,
            WindowLabel: windowLabel,
            DaysRemaining: daysRemaining,
            IsAmountWithinBalance: isAmountWithinBalance,
            BalanceLabel: balanceLabel,
            MaxRefundableAmountMinorUnits: maxRefundable,
            Errors: errors);
    }

    public Task EnforceVelocityLimitAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"velocity:refund:{merchantId}";
        if (_memoryCache.TryGetValue<List<DateTime>>(cacheKey, out var history) && history != null)
        {
            lock (history)
            {
                var cutoff = DateTime.UtcNow - VelocityWindow;
                history.RemoveAll(t => t < cutoff);

                if (history.Count >= MaxRefundsPerVelocityWindow)
                {
                    _logger.LogWarning(
                        "Fraud velocity limit exceeded for merchant {MerchantId}: {Count} refunds in last {Minutes} minutes.",
                        merchantId, history.Count, VelocityWindow.TotalMinutes);

                    throw new DomainException(
                        StatusCodes.Status429TooManyRequests,
                        "refund.velocity_limit_exceeded",
                        $"Refund velocity limit reached ({MaxRefundsPerVelocityWindow} refunds per {VelocityWindow.TotalMinutes} minutes). Please wait before submitting more refund requests.");
                }
            }
        }

        return Task.CompletedTask;
    }

    public Task RecordSuccessfulRefundVelocityAsync(Guid merchantId, CancellationToken cancellationToken = default)
    {
        var cacheKey = $"velocity:refund:{merchantId}";
        var history = _memoryCache.GetOrCreate(cacheKey, entry =>
        {
            entry.SlidingExpiration = TimeSpan.FromMinutes(20);
            return new List<DateTime>();
        });

        if (history != null)
        {
            lock (history)
            {
                history.Add(DateTime.UtcNow);
                var cutoff = DateTime.UtcNow - VelocityWindow;
                history.RemoveAll(t => t < cutoff);
            }
        }

        return Task.CompletedTask;
    }
}

