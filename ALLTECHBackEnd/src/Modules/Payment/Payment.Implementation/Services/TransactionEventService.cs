using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Append-only transaction event log (PAY-01-T09). For every payment status
/// transition a row is inserted with a canonical JSON payload and its SHA-256
/// hash. Rows are never updated or deleted; the hash makes tampering detectable.
/// Owner: Tsedey (PAY-01-T09)
/// </summary>
public class TransactionEventService : ITransactionEventService
{
    private readonly PaymentDbContext _db;
    private readonly ILogger<TransactionEventService> _logger;

    private static readonly JsonSerializerOptions PayloadSerializerOptions = new()
    {
        // Deterministic: fixed member order (dictionary insertion order) so the
        // hash is stable for identical event data.
        WriteIndented = false
    };

    public TransactionEventService(
        PaymentDbContext db,
        ILogger<TransactionEventService> logger)
    {
        _db = db;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<TransactionEvent> AppendAsync(
        TransactionEventRequest request,
        CancellationToken cancellationToken = default)
    {
        var occurredAt = request.OccurredAtUtc ?? DateTime.UtcNow;
        var payload = BuildCanonicalPayload(request, occurredAt);

        var evt = new TransactionEvent
        {
            PaymentIntentId = request.PaymentIntentId,
            EventType = request.EventType,
            FromStatus = request.FromStatus,
            ToStatus = request.ToStatus,
            PaymentAttemptId = request.PaymentAttemptId,
            ProviderCode = request.ProviderCode,
            ProviderReference = request.ProviderReference,
            ActorType = request.ActorType,
            ActorId = request.ActorId,
            Reason = request.Reason,
            CorrelationId = request.CorrelationId,
            OccurredAtUtc = occurredAt,
            PayloadJson = payload,
            PayloadHash = TransactionEventHasher.Compute(payload)
        };

        _db.TransactionEvents.Add(evt);
        await _db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Recorded transaction event {EventType} for intent {IntentId} ({From} -> {To}), hash {Hash}",
            evt.EventType, evt.PaymentIntentId, evt.FromStatus ?? "(new)", evt.ToStatus, evt.PayloadHash[..12]);

        return evt;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TransactionEventDto>?> GetTimelineAsync(
        Guid paymentIntentId,
        CancellationToken cancellationToken = default)
    {
        var intentExists = await _db.PaymentIntents
            .AsNoTracking()
            .AnyAsync(i => i.Id == paymentIntentId, cancellationToken);

        if (!intentExists) return null;

        var events = await _db.TransactionEvents
            .AsNoTracking()
            .Where(e => e.PaymentIntentId == paymentIntentId)
            .OrderBy(e => e.OccurredAtUtc)
            .ThenBy(e => e.CreatedAtUtc)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

        return events.Select(MapToDto).ToList();
    }

    // ── Private ──────────────────────────────────────────────────────────

    /// <summary>
    /// Builds the canonical hash-input payload. Fixed member order keeps the
    /// hash deterministic for identical event data. Public for test access.
    /// </summary>
    public static string BuildCanonicalPayload(TransactionEventRequest request, DateTime occurredAtUtc)
    {
        // Dictionary preserves insertion order under System.Text.Json.
        var payload = new Dictionary<string, object?>
        {
            ["eventType"] = request.EventType,
            ["paymentIntentId"] = request.PaymentIntentId,
            ["fromStatus"] = request.FromStatus,
            ["toStatus"] = request.ToStatus,
            ["paymentAttemptId"] = request.PaymentAttemptId,
            ["providerCode"] = request.ProviderCode,
            ["providerReference"] = request.ProviderReference,
            ["actorType"] = request.ActorType,
            ["actorId"] = request.ActorId,
            ["reason"] = request.Reason,
            ["correlationId"] = request.CorrelationId,
            ["occurredAtUtc"] = occurredAtUtc.ToString("O")
        };

        return JsonSerializer.Serialize(payload, PayloadSerializerOptions);
    }

    private static TransactionEventDto MapToDto(TransactionEvent e) => new(
        e.Id,
        e.PaymentIntentId,
        e.EventType,
        e.FromStatus,
        e.ToStatus,
        e.ProviderCode,
        e.ProviderReference,
        e.ActorType,
        e.ActorId,
        e.Reason,
        e.PayloadHash,
        e.CorrelationId,
        e.OccurredAtUtc);
}
