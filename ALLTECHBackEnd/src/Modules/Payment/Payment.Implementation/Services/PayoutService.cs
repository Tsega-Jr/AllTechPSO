using AllTech.Shared.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services;

public class PayoutService : IPayoutService
{
    private const long HighValueThresholdMinorUnits = 50_000_00; // 50,000.00 ETB
    private readonly PaymentDbContext _dbContext;
    private readonly ILedgerService _ledgerService;
    private readonly IOutboxService _outboxService;
    private readonly ILogger<PayoutService> _logger;

    private readonly IEnvironmentContext? _environmentContext;

    public PayoutService(
        PaymentDbContext dbContext,
        ILedgerService ledgerService,
        IOutboxService outboxService,
        ILogger<PayoutService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _environmentContext = environmentContext;
        _dbContext = dbContext;
        _ledgerService = ledgerService;
        _outboxService = outboxService;
        _logger = logger;
    }

    public async Task<PayoutDto> RequestPayoutAsync(
        CreatePayoutRequestDto request,
        CancellationToken cancellationToken = default)
    {
        ValidatePayoutRequest(request);
        var currency = string.IsNullOrWhiteSpace(request.Currency) ? "ETB" : request.Currency.ToUpperInvariant();

        // Idempotency: the same key with the same body returns the original payout and moves no money.
        // The same key with a different body is refused, so a captured request cannot be altered and replayed.
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();
        var requestHash = PayoutRequestHash(request, currency);
        if (idempotencyKey is not null)
        {
            var existing = await _dbContext.Payouts.AsNoTracking()
                .FirstOrDefaultAsync(p => p.MerchantId == request.MerchantId && p.IdempotencyKey == idempotencyKey, cancellationToken);
            if (existing is not null)
            {
                if (existing.RequestHash == requestHash)
                {
                    return MapToDto(existing);
                }

                throw new DomainException(StatusCodes.Status409Conflict, "payout.idempotency_conflict",
                    "This Idempotency-Key was already used for a different payout request.");
            }
        }

        var balance = await _ledgerService.GetMerchantBalanceAsync(request.MerchantId, currency, cancellationToken);
        var pendingTotal = await GetPendingPayoutTotalAsync(request.MerchantId, currency, cancellationToken);
        var availableSettleable = balance.AvailableBalance - pendingTotal;

        if (request.Amount > availableSettleable)
        {
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.insufficient_balance",
                $"Requested payout of {request.Amount} exceeds available balance {availableSettleable}.");
        }

        var requiresHold = request.Amount >= HighValueThresholdMinorUnits;
        var payout = CreatePayoutEntity(request, currency, requiresHold, CurrentIsSandbox);
        payout.IdempotencyKey = idempotencyKey;
        payout.RequestHash = requestHash;

        _dbContext.Payouts.Add(payout);
        await _dbContext.SaveChangesAsync(cancellationToken);

        if (!requiresHold)
        {
            await _ledgerService.SettlePayoutToLedgerAsync(payout, cancellationToken);
            await _outboxService.EnqueuePayoutEventAsync(payout, "settlement.paid", null, null, cancellationToken);
        }
        else
        {
            await _outboxService.EnqueuePayoutEventAsync(payout, "payout.created", null, null, cancellationToken);
        }

        _logger.LogInformation("Processed payout {PayoutId} for merchant {MerchantId}: {Status}",
            payout.Id, payout.MerchantId, payout.Status);

        return MapToDto(payout);
    }

    public async Task<PayoutDto> ApprovePayoutAsync(
        Guid payoutId,
        string? approvedBy = null,
        CancellationToken cancellationToken = default)
    {
        var payout = await _dbContext.Payouts
            .FirstOrDefaultAsync(p => p.Id == payoutId, cancellationToken);

        if (payout == null)
            throw new DomainException(StatusCodes.Status404NotFound, "payout.not_found", "Payout not found.");

        if (payout.Status != "pending_approval" && payout.Status != "pending")
        {
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.invalid_status",
                $"Payout is in '{payout.Status}' state and cannot be approved.");
        }

        var balance = await _ledgerService.GetMerchantBalanceAsync(payout.MerchantId, payout.Currency, cancellationToken);
        if (payout.Amount > balance.AvailableBalance)
        {
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.insufficient_balance",
                $"Merchant balance {balance.AvailableBalance} insufficient to disburse payout {payout.Amount}.");
        }

        payout.Status = "paid";
        payout.RequiresComplianceHold = false;
        payout.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await _ledgerService.SettlePayoutToLedgerAsync(payout, cancellationToken);
        await _outboxService.EnqueuePayoutEventAsync(payout, "settlement.paid", null, null, cancellationToken);

        _logger.LogInformation("Approved and disbursed high-value payout {PayoutId} by {ApprovedBy}", payoutId, approvedBy ?? "Admin");
        return MapToDto(payout);
    }

    public async Task<PayoutDto> CancelPayoutAsync(
        Guid payoutId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var payout = await _dbContext.Payouts
            .FirstOrDefaultAsync(p => p.Id == payoutId, cancellationToken);

        if (payout == null)
            throw new DomainException(StatusCodes.Status404NotFound, "payout.not_found", "Payout not found.");

        if (payout.Status == "paid")
        {
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.already_paid",
                "Cannot cancel a payout that has already been disbursed.");
        }

        payout.Status = "canceled";
        payout.FailureReason = reason ?? "Canceled by user or administrator";
        payout.RequiresComplianceHold = false;
        payout.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        await _outboxService.EnqueuePayoutEventAsync(payout, "payout.canceled", null, null, cancellationToken);

        _logger.LogInformation("Canceled payout {PayoutId} with reason: {Reason}", payoutId, payout.FailureReason);
        return MapToDto(payout);
    }

    public async Task<PayoutDto> GetPayoutByIdAsync(Guid payoutId, CancellationToken cancellationToken = default)
    {
        var payout = await _dbContext.Payouts
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == payoutId, cancellationToken);

        if (payout == null)
            throw new DomainException(StatusCodes.Status404NotFound, "payout.not_found", "Payout not found.");

        return MapToDto(payout);
    }

    public async Task<IReadOnlyList<PayoutDto>> GetMerchantPayoutsAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var payouts = await _dbContext.Payouts
            .AsNoTracking()
            .Where(p => p.MerchantId == merchantId && p.IsSandbox == CurrentIsSandbox)
            .OrderByDescending(p => p.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

        return payouts.Select(MapToDto).ToList();
    }

    private static void ValidatePayoutRequest(CreatePayoutRequestDto request)
    {
        if (request.Amount <= 0)
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.invalid_amount", "Payout amount must be greater than zero.");

        if (string.IsNullOrWhiteSpace(request.DestinationType))
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.invalid_destination_type", "Destination type is required.");

        if (string.IsNullOrWhiteSpace(request.DestinationRef))
            throw new DomainException(StatusCodes.Status400BadRequest, "payout.invalid_destination_ref", "Destination account or phone number reference is required.");
    }

    private async Task<long> GetPendingPayoutTotalAsync(Guid merchantId, string currency, CancellationToken ct)
    {
        return await _dbContext.Payouts
            .AsNoTracking()
            .Where(p => p.MerchantId == merchantId
                     && p.IsSandbox == CurrentIsSandbox
                     && p.Currency == currency
                     && (p.Status == "pending" || p.Status == "pending_approval" || p.Status == "in_transit"))
            .SumAsync(p => p.Amount, ct);
    }

    private bool CurrentIsSandbox => _environmentContext?.IsSandbox == true;

    private static string PayoutRequestHash(CreatePayoutRequestDto request, string currency)
    {
        var canonical = string.Join('|', request.MerchantId, request.Amount, currency,
            request.DestinationType ?? "", request.DestinationRef ?? "", request.Description ?? "");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(canonical)));
    }

    private static Payout CreatePayoutEntity(CreatePayoutRequestDto req, string currency, bool requiresHold, bool isSandbox)
    {
        return new Payout
        {
            IsSandbox = isSandbox,
            MerchantId = req.MerchantId,
            Amount = req.Amount,
            Currency = currency,
            Status = requiresHold ? "pending_approval" : "paid",
            RequiresComplianceHold = requiresHold,
            DestinationType = req.DestinationType,
            DestinationRef = req.DestinationRef,
            BankFileReference = $"BNK-TRF-{Guid.NewGuid():N}"[..18].ToUpperInvariant(),
            Metadata = req.Metadata ?? "{}"
        };
    }

    private static PayoutDto MapToDto(Payout p) => new(
        p.Id,
        p.MerchantId,
        p.Amount,
        p.Currency,
        p.Status,
        p.DestinationType,
        p.DestinationRef,
        p.BankFileReference,
        p.RequiresComplianceHold,
        p.CutoffTime,
        p.FailureReason,
        p.CreatedAtUtc,
        p.UpdatedAtUtc);
}
