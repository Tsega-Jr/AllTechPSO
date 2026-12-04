using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Interfaces;

/// <summary>
/// Service contract for transactional outbox enqueueing and management.
/// </summary>
public interface IOutboxService
{
    Task<OutboxMessage> EnqueuePaymentEventAsync(
        PaymentIntent intent,
        string eventType,
        string? webhookUrl = null,
        string? signingSecret = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// A refund event (e.g. refund.completed) whose data is the refund itself, with the payment it
    /// belongs to and the running refund totals.
    /// </summary>
    Task<OutboxMessage> EnqueueRefundEventAsync(
        PaymentIntent intent,
        Transaction refund,
        string eventType,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<OutboxMessage> EnqueuePayoutEventAsync(
        Payout payout,
        string eventType,
        string? webhookUrl = null,
        string? signingSecret = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<OutboxMessage>> GetRecentMessagesAsync(
        Guid? merchantId = null,
        string? status = null,
        int limit = 50,
        CancellationToken cancellationToken = default);

    Task<OutboxMessage?> RetryMessageAsync(
        Guid messageId,
        CancellationToken cancellationToken = default);
}
