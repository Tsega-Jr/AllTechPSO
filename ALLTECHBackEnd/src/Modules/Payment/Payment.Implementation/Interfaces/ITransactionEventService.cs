using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Interfaces;

/// <summary>
/// Append-only transaction event timeline (PAY-01-T09).
/// Writers call <see cref="AppendAsync"/> on every payment status transition;
/// readers use <see cref="GetTimelineAsync"/> for the full audit trail.
/// There is intentionally no update or delete API.
/// </summary>
public interface ITransactionEventService
{
    /// <summary>Writes one immutable transition event. Returns the persisted row.</summary>
    Task<TransactionEvent> AppendAsync(
        TransactionEventRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Chronological event timeline for one payment intent, or null when the
    /// intent does not exist (so callers can 404).
    /// </summary>
    Task<IReadOnlyList<TransactionEventDto>?> GetTimelineAsync(
        Guid paymentIntentId,
        CancellationToken cancellationToken = default);
}
