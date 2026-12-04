using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IMerchantApiClient
{
    Task<MerchantProfileDto?> GetMerchantAsync(Guid merchantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The merchant's registered webhook endpoints with their signing secrets; an empty list when
    /// there are none, null when the Merchant module could not be asked (retry later).
    /// </summary>
    Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(Guid merchantId, CancellationToken cancellationToken = default);

    /// <summary>Checks a merchant's secret API key with the Merchant module (cached briefly).</summary>
    Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default);

    /// <summary>Records a delivery attempt in the merchant's delivery history; false if it wasn't recorded.</summary>
    Task<bool> ReportWebhookDeliveryAsync(WebhookDeliveryReportDto report, CancellationToken cancellationToken = default);

    /// <summary>
    /// Signing secret of the merchant's active webhook endpoint for this callback URL, or null.
    /// Null means no secret is known, and the webhook must not be sent.
    /// </summary>
    Task<string?> GetWebhookSigningSecretAsync(
        Guid merchantId,
        string callbackUrl,
        bool isSandbox,
        CancellationToken cancellationToken = default) => Task.FromResult<string?>(null);
}

