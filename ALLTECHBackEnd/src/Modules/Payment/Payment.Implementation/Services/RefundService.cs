using AllTech.Shared.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services;

public class RefundService : IRefundService
{
    private readonly PaymentDbContext _dbContext;
    private readonly ILedgerService _ledgerService;
    private readonly IOutboxService _outboxService;
    private readonly ITransactionEventService _transactionEvents;
    private readonly ILogger<RefundService> _logger;

    private readonly IEnvironmentContext? _environmentContext;

    public RefundService(
        PaymentDbContext dbContext,
        ILedgerService ledgerService,
        IOutboxService outboxService,
        ITransactionEventService transactionEvents,
        ILogger<RefundService> logger,
        IEnvironmentContext? environmentContext = null)
    {
        _environmentContext = environmentContext;
        _dbContext = dbContext;
        _ledgerService = ledgerService;
        _outboxService = outboxService;
        _transactionEvents = transactionEvents;
        _logger = logger;
    }

    public async Task<RefundDto> CreateRefundAsync(
        CreateRefundRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (request.Amount <= 0)
            throw new DomainException(StatusCodes.Status400BadRequest, "refund.invalid_amount", "Refund amount must be greater than zero.");

        // One transaction with the payment's row locked: the balance check, the ledger entries and the
        // status change commit together, and a concurrent refund of the same payment waits here and then
        // sees this one. Without the lock both could pass the check and refund more than was paid.
        var (intent, refundTx, alreadyRefunded, priorStatusForEvent) = await PaymentDbTransactions.RunAsync(_dbContext, async () =>
        {
            await PaymentDbTransactions.LockIntentAsync(_dbContext, request.PaymentIntentId, cancellationToken);

            var lockedIntent = await _dbContext.PaymentIntents
                .FirstOrDefaultAsync(i => i.Id == request.PaymentIntentId, cancellationToken);

            if (lockedIntent == null)
                throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found.");

            // The lock may have waited for another refund: make sure we see its committed status.
            await _dbContext.Entry(lockedIntent).ReloadAsync(cancellationToken);

            if (!IsRefundableStatus(lockedIntent.Status))
                throw new DomainException(StatusCodes.Status400BadRequest, "refund.not_allowed", $"Cannot refund payment with status '{lockedIntent.Status}'.");

            var refundedSoFar = await _dbContext.Transactions
                .Where(t => t.PaymentIntentId == lockedIntent.Id && t.Type == "refund" && t.Status == "succeeded")
                .SumAsync(t => (long?)t.Amount, cancellationToken) ?? 0;

            var remaining = lockedIntent.Amount - refundedSoFar;
            if (request.Amount > remaining)
                throw new DomainException(StatusCodes.Status400BadRequest, "refund.exceeds_balance", $"Refund amount {request.Amount} exceeds refundable balance {remaining}.");

            var settled = await _ledgerService.SettleRefundToLedgerAsync(lockedIntent.Id, request.Amount, request.Reason, cancellationToken);

            var prior = lockedIntent.Status;
            lockedIntent.Status = refundedSoFar + request.Amount >= lockedIntent.Amount ? "refunded" : "partially_refunded";
            lockedIntent.UpdatedAtUtc = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);

            return (lockedIntent, settled, refundedSoFar, prior);
        }, cancellationToken);

        var newTotalRefunded = alreadyRefunded + request.Amount;

        await RecordRefundTransitionSafelyAsync(intent, priorStatusForEvent, refundTx,
            $"Refund of {request.Amount} {intent.Currency}{(string.IsNullOrWhiteSpace(request.Reason) ? string.Empty : $": {request.Reason}")}",
            cancellationToken);

        await EnqueueRefundOutboxAsync(intent, refundTx, request.Reason, cancellationToken);

        return new RefundDto(
            refundTx.Id,
            intent.Id,
            intent.MerchantId,
            request.Amount,
            intent.Currency,
            refundTx.Status,
            request.Reason,
            newTotalRefunded,
            intent.Amount - newTotalRefunded,
            refundTx.CreatedAtUtc);
    }

    public async Task<IReadOnlyList<RefundDto>> GetRefundsForIntentAsync(
        Guid paymentIntentId,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == paymentIntentId, cancellationToken);

        if (intent == null) return [];

        var refunds = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.PaymentIntentId == paymentIntentId && t.Type == "refund")
            .OrderByDescending(t => t.CreatedAtUtc)
            .ToListAsync(cancellationToken);

        long cumulative = 0;
        return refunds.Select(r =>
        {
            cumulative += r.Amount;
            return new RefundDto(
                r.Id,
                paymentIntentId,
                r.MerchantId,
                r.Amount,
                r.Currency,
                r.Status,
                r.Description,
                cumulative,
                intent.Amount - cumulative,
                r.CreatedAtUtc);
        }).ToList();
    }

    public async Task<IReadOnlyList<RefundDto>> GetRefundsForMerchantAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var isSandbox = _environmentContext?.IsSandbox == true;
        var refunds = await _dbContext.Transactions
            .AsNoTracking()
            .Where(t => t.MerchantId == merchantId && t.Type == "refund" && t.IsSandbox == isSandbox)
            .OrderByDescending(t => t.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);

        return refunds.Select(r => new RefundDto(
            r.Id,
            r.PaymentIntentId ?? Guid.Empty,
            r.MerchantId,
            r.Amount,
            r.Currency,
            r.Status,
            r.Description,
            r.Amount,
            0,
            r.CreatedAtUtc)).ToList();
    }

    private static bool IsRefundableStatus(string status)
    {
        var normalized = status.ToLowerInvariant();
        return normalized is "succeeded" or "captured" or "partially_refunded";
    }

    /// <summary>Records one append-only refund transition event (PAY-01-T09); never fails the refund flow.</summary>
    private async Task RecordRefundTransitionSafelyAsync(
        PaymentIntent intent,
        string? fromStatus,
        Transaction refundTx,
        string reason,
        CancellationToken cancellationToken)
    {
        try
        {
            await _transactionEvents.AppendAsync(new TransactionEventRequest(
                intent.Id,
                $"payment.{intent.Status}",
                fromStatus,
                intent.Status,
                ProviderReference: refundTx.ProviderReference,
                ActorType: "merchant",
                Reason: reason), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record refund transaction event for intent {IntentId}", intent.Id);
        }
    }

    private async Task EnqueueRefundOutboxAsync(
        PaymentIntent intent,
        Transaction refundTx,
        string? reason,
        CancellationToken cancellationToken)
    {
        try
        {
            // Refunds settle immediately, so the merchant hears "refund.completed": the event the
            // portal lets them subscribe to and documents.
            await _outboxService.EnqueueRefundEventAsync(intent, refundTx, "refund.completed", reason, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enqueue refund.completed outbox notification for intent {Id}", intent.Id);
        }
    }
}
