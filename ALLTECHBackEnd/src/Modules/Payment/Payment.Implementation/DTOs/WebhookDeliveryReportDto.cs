using System;

namespace AllTech.Payments.Implementation.DTOs;

/// <summary>
/// One attempt to deliver an event to a merchant's registered endpoint, reported to the Merchant
/// module for the portal's delivery history. DeliveryId is the outbox row; EventId is the event id
/// the merchant sees (X-Event-Id).
/// </summary>
public sealed record WebhookDeliveryReportDto(
    Guid DeliveryId,
    Guid MerchantId,
    Guid EndpointId,
    string EventId,
    string EventType,
    string PayloadJson,
    int AttemptNumber,
    bool IsSuccess,
    bool WillRetry,
    int? ResponseStatusCode,
    string? ResponseSummary,
    long? DurationMs,
    DateTime AttemptedAtUtc,
    DateTime? NextRetryAtUtc);
