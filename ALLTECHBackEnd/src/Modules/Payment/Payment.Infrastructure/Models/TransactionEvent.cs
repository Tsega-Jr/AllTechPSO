using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Append-only, tamper-evident event log for payment transitions (PAY-01-T09).
/// One row is written for every status change of a PaymentIntent; rows are
/// never updated or deleted. <see cref="PayloadHash"/> (SHA-256 hex of
/// <see cref="PayloadJson"/>) makes each recorded payload verifiable.
/// Intentionally has no FK to PaymentIntent: audit history must survive
/// independently and never cascade-delete.
/// Owner: Tsedey (PAY-01-T09)
/// </summary>
public class TransactionEvent : BaseEntity
{
    public Guid PaymentIntentId { get; set; }

    /// <summary>e.g. payment.created | payment.pending | payment.succeeded | payment.failed | payment.expired | payment.refunded</summary>
    public string EventType { get; set; } = string.Empty;

    /// <summary>Status before the transition (null when the intent is created).</summary>
    public string? FromStatus { get; set; }

    /// <summary>Status after the transition.</summary>
    public string ToStatus { get; set; } = string.Empty;

    public Guid? PaymentAttemptId { get; set; }
    public string? ProviderCode { get; set; }

    /// <summary>Provider-side transaction reference at the time of the transition.</summary>
    public string? ProviderReference { get; set; }

    /// <summary>system | merchant | customer | staff</summary>
    public string ActorType { get; set; } = "system";
    public Guid? ActorId { get; set; }
    public string? Reason { get; set; }

    /// <summary>Canonical JSON payload — the hash input (jsonb).</summary>
    public string PayloadJson { get; set; } = "{}";

    /// <summary>SHA-256 hex digest of <see cref="PayloadJson"/> — tamper-evident.</summary>
    public string PayloadHash { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
