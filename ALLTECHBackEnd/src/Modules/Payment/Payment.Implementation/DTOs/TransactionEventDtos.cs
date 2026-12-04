namespace AllTech.Payments.Implementation.DTOs;

/// <summary>
/// Input for one append-only transition event (PAY-01-T09).
/// Built by transition sites; the service owns payload serialization + hashing.
/// </summary>
public sealed record TransactionEventRequest(
    Guid PaymentIntentId,
    string EventType,
    string? FromStatus,
    string ToStatus,
    Guid? PaymentAttemptId = null,
    string? ProviderCode = null,
    string? ProviderReference = null,
    string ActorType = "system",
    Guid? ActorId = null,
    string? Reason = null,
    string? CorrelationId = null,
    DateTime? OccurredAtUtc = null);

/// <summary>
/// Public timeline entry for <c>GET /transactions/&#123;id&#125;/events</c>.
/// Exposes the payload hash so callers can verify integrity, but not the raw
/// payload (it contains internal metadata).
/// </summary>
public sealed record TransactionEventDto(
    Guid Id,
    Guid PaymentIntentId,
    string EventType,
    string? FromStatus,
    string ToStatus,
    string? ProviderCode,
    string? ProviderReference,
    string ActorType,
    Guid? ActorId,
    string? Reason,
    string PayloadHash,
    string? CorrelationId,
    DateTime OccurredAtUtc);
