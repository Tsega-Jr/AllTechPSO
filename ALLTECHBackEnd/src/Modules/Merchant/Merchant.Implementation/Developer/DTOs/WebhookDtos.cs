using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record WebhookEndpointDto(
    Guid Id,
    Guid DeveloperId,
    string Url,
    string SigningSecretHash,
    string Status,
    DateTime CreatedAtUtc);

public sealed record WebhookSubscriptionDto(
    Guid Id,
    Guid EndpointId,
    string EventType,
    bool Enabled);

public sealed record WebhookDeliveryAttemptDto(
    Guid Id,
    int AttemptNumber,
    bool IsSuccess,
    int? ResponseStatusCode,
    string? ResponseBodySummary,
    long? DurationMs,
    DateTime AttemptedAtUtc);

public sealed record MerchantWebhookDeliveryDto(
    Guid Id,
    Guid WebhookEndpointId,
    string EndpointUrl,
    string EventType,
    string Status,
    int AttemptCount,
    int? LastStatusCode,
    long? LastDurationMs,
    string? PayloadMasked,
    string? ResponseSummary,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc,
    IReadOnlyList<WebhookDeliveryAttemptDto>? Attempts = null);

public sealed record WebhookDeliveryDto(
    Guid Id,
    Guid SubscriptionId,
    string EventType,
    string Payload,
    string Status,
    int Attempt,
    DateTime? DeliveredAtUtc,
    int? StatusCode = null,
    long? DurationMs = null,
    string? EndpointUrl = null);

public sealed record MerchantWebhookEndpointDto(
    Guid Id,
    Guid ApplicationId,
    string Url,
    string Environment,
    string SigningSecretMasked,
    string? SigningSecret,
    IReadOnlyList<string> EventTypes,
    string Status,
    string? Description,
    DateTime CreatedAtUtc);

public sealed record CreateMerchantWebhookRequest(
    string Url,
    List<string>? EventTypes = null,
    string? Description = null,
    string? Environment = null);

public sealed record UpdateMerchantWebhookRequest(
    string Url,
    List<string>? EventTypes = null,
    string? Description = null);

public sealed record ToggleWebhookEndpointStatusRequest(
    bool IsActive);

public sealed record WebhookTestPingResponse(
    bool Success,
    int? StatusCode,
    string Message,
    long ElapsedMilliseconds);

public sealed record WebhookEventInfoDto(
    string Code,
    string Name,
    string Category,
    string Description,
    string SamplePayloadJson);

public sealed record UpdateWebhookSubscriptionsRequest(
    List<string> EventTypes);
/// <summary>
/// A merchant's webhook endpoint as the Payment module needs it to deliver events: where to send,
/// which events (enum names; empty means every event) and the signing secret the merchant was shown.
/// Only ever returned on the internal, key-protected route.
/// </summary>
public sealed record InternalWebhookEndpointDto(
    Guid Id,
    string Url,
    bool IsActive,
    bool IsSandbox,
    string? SigningSecret,
    IReadOnlyList<string> Events);

/// <summary>
/// One delivery attempt the Payment module made to a merchant's registered endpoint, recorded so the
/// merchant portal's delivery history shows real events. DeliveryId is the Payment outbox row, so
/// repeated reports of the same attempt are idempotent.
/// </summary>
public sealed record InternalWebhookDeliveryReport(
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
