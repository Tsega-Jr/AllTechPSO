using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IWebhookService
{
    /// <summary>
    /// Signing secret of the merchant's active webhook endpoint for this callback URL and mode,
    /// or null when no active endpoint matches. Used by the Payment service to sign deliveries.
    /// </summary>
    Task<string?> ResolveActiveSigningSecretAsync(Guid merchantId, string callbackUrl, bool isSandbox, CancellationToken ct = default);

    Task<IReadOnlyList<MerchantWebhookEndpointDto>> GetMerchantEndpointsAsync(Guid userId, string? environment = null, CancellationToken ct = default);
    Task<MerchantWebhookEndpointDto> CreateMerchantEndpointAsync(Guid userId, CreateMerchantWebhookRequest request, CancellationToken ct = default);
    Task<MerchantWebhookEndpointDto> UpdateMerchantEndpointAsync(Guid userId, Guid endpointId, UpdateMerchantWebhookRequest request, CancellationToken ct = default);
    Task<MerchantWebhookEndpointDto> ToggleMerchantEndpointStatusAsync(Guid userId, Guid endpointId, ToggleWebhookEndpointStatusRequest request, CancellationToken ct = default);
    Task<MerchantWebhookEndpointDto> RotateMerchantEndpointSecretAsync(Guid userId, Guid endpointId, CancellationToken ct = default);
    Task<bool> RevokeMerchantEndpointSecretAsync(Guid userId, Guid endpointId, CancellationToken ct = default);
    Task<bool> DeleteMerchantEndpointAsync(Guid userId, Guid endpointId, CancellationToken ct = default);
    Task<WebhookTestPingResponse> SendTestPingAsync(Guid userId, Guid endpointId, CancellationToken ct = default);
    Task<IReadOnlyList<WebhookEventInfoDto>> GetSupportedEventsAsync(CancellationToken ct = default);
    Task<MerchantWebhookEndpointDto> UpdateSubscriptionsAsync(Guid userId, Guid endpointId, UpdateWebhookSubscriptionsRequest request, CancellationToken ct = default);

    /// <summary>Every endpoint the merchant registered, with decrypted secrets, for internal event delivery.</summary>
    Task<IReadOnlyList<InternalWebhookEndpointDto>> GetEndpointsForDeliveryAsync(Guid merchantId, CancellationToken ct = default);

    /// <summary>Records a delivery attempt made by the Payment module; false when it doesn't belong to this merchant's endpoints.</summary>
    Task<bool> RecordDeliveryAttemptAsync(InternalWebhookDeliveryReport report, CancellationToken ct = default);

    Task<IReadOnlyList<MerchantWebhookDeliveryDto>> GetMerchantDeliveriesAsync(
        Guid userId,
        Guid? endpointId = null,
        string? status = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int limit = 50,
        CancellationToken ct = default);

    Task<MerchantWebhookDeliveryDto> GetMerchantDeliveryDetailAsync(
        Guid userId,
        Guid deliveryId,
        CancellationToken ct = default);

    Task<MerchantWebhookDeliveryDto> RetryMerchantDeliveryAsync(
        Guid userId,
        Guid deliveryId,
        CancellationToken ct = default);

    Task<IReadOnlyList<WebhookEndpointDto>> ListEndpointsAsync(Guid developerId, CancellationToken ct = default);
    Task<WebhookEndpointDto> GetEndpointAsync(Guid id, CancellationToken ct = default);
    Task<WebhookEndpointDto> CreateEndpointAsync(WebhookEndpointDto endpoint, CancellationToken ct = default);
    Task<IReadOnlyList<WebhookDeliveryDto>> ListDeliveriesAsync(Guid endpointId, CancellationToken ct = default);
    Task<IReadOnlyList<WebhookDeliveryDto>> RetryAsync(Guid deliveryId, CancellationToken ct = default);
}