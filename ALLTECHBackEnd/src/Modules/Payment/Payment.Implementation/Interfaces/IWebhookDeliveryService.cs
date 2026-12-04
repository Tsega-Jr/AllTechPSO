using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

/// <summary>
/// Delivers outbound webhook events to merchants after payment state changes.
/// The payload is JSON-serialized, then signed with HMAC-SHA256 using the
/// merchant's webhook secret, and delivered via HTTP POST.
/// </summary>
public interface IWebhookDeliveryService
{
    /// <summary>
    /// Serializes the event payload, computes the HMAC-SHA256 signature,
    /// and POSTs it to the merchant's registered callback URL.
    /// </summary>
    /// <param name="callbackUrl">Merchant's webhook endpoint URL.</param>
    /// <param name="webhookSecret">Shared HMAC secret for this merchant.</param>
    /// <param name="payload">The event data to deliver.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if the merchant endpoint returned 2xx, false otherwise.</returns>
    Task<bool> DeliverAsync(
        string callbackUrl,
        string webhookSecret,
        WebhookPayloadDto payload,
        CancellationToken cancellationToken = default);
}
