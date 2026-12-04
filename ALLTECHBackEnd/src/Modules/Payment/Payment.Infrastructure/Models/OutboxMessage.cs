using System;
using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Transactional outbox entity for reliable, zero-loss event and webhook dispatch.
/// Written in the same DB transaction as payment state transitions.
/// </summary>
public class OutboxMessage : BaseEntity
{
    public string EventId { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public Guid MerchantId { get; set; }
    public Guid? PaymentIntentId { get; set; }
    public string TargetUrl { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string? SigningSecret { get; set; }
    /// <summary>
    /// Set on a delivery to a webhook endpoint the merchant registered on the portal. Its URL and
    /// signing secret are looked up from the Merchant module at send time and never stored here.
    /// </summary>
    public Guid? WebhookEndpointId { get; set; }
    /// <summary>pending | processing | delivered | failed | dead | skipped | fanned_out</summary>
    public string Status { get; set; } = "pending";
    public int Attempts { get; set; }
    public DateTime NextAttemptAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ProcessedAtUtc { get; set; }
    public string? LastError { get; set; }
    public string? CorrelationId { get; set; }
    public int? ResponseStatusCode { get; set; }
}
