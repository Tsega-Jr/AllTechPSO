using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Decides which of a merchant's registered webhook endpoints receive an outbox event.
/// </summary>
public static class WebhookEndpointRouting
{
    /// <summary>Separates the shared event id from the endpoint in a per-endpoint delivery's EventId.</summary>
    public const char DeliverySeparator = '~';

    /// <summary>
    /// The portal subscription names (Merchant module WebhookEventType) that cover a Payment event.
    /// An event with no entry still reaches endpoints that subscribe to every event.
    /// </summary>
    private static readonly Dictionary<string, string[]> Subscriptions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["payment.created"] = ["PaymentCreated"],
        ["payment.pending"] = ["PaymentPending"],
        ["payment.requires_action"] = ["PaymentPending"],
        ["payment.processing"] = ["PaymentPending"],
        ["payment.succeeded"] = ["PaymentSucceeded"],
        ["payment.success"] = ["PaymentSucceeded"],
        ["payment.paid"] = ["PaymentSucceeded"],
        ["payment.failed"] = ["PaymentFailed"],
        ["payment.canceled"] = ["PaymentCancelled"],
        ["payment.cancelled"] = ["PaymentCancelled"],
        ["payment.expired"] = ["PaymentExpired"],
        ["refund.created"] = ["RefundCreated"],
        ["refund.completed"] = ["RefundCompleted", "RefundSucceeded"],
        ["refund.failed"] = ["RefundFailed"],
        ["settlement.paid"] = ["SettlementPaid"]
    };

    public static IReadOnlyList<string> SubscriptionsFor(string eventType)
        => Subscriptions.TryGetValue(eventType?.Trim() ?? string.Empty, out var names) ? names : [];

    /// <summary>Events about a merchant's own money; only these go to the merchant's endpoints.</summary>
    public static bool IsMerchantEvent(string? eventType)
        => !string.IsNullOrWhiteSpace(eventType) &&
           (eventType.StartsWith("payment.", StringComparison.OrdinalIgnoreCase) ||
            eventType.StartsWith("refund.", StringComparison.OrdinalIgnoreCase) ||
            eventType.StartsWith("settlement.", StringComparison.OrdinalIgnoreCase) ||
            eventType.StartsWith("payout.", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Active, in the event's mode (test events never reach live endpoints and vice versa), holding a
    /// secret the merchant can verify with, and subscribed to the event (no subscriptions = every event).
    /// </summary>
    public static bool Receives(RegisteredWebhookEndpointDto endpoint, string eventType, bool isSandbox)
    {
        if (!endpoint.IsActive || endpoint.IsSandbox != isSandbox ||
            string.IsNullOrWhiteSpace(endpoint.SigningSecret) || string.IsNullOrWhiteSpace(endpoint.Url))
        {
            return false;
        }

        if (endpoint.Events is null || endpoint.Events.Count == 0)
        {
            return true;
        }

        var wanted = SubscriptionsFor(eventType);
        return endpoint.Events.Any(e => wanted.Contains(e, StringComparer.OrdinalIgnoreCase));
    }

    public static string DeliveryEventId(string eventId, Guid endpointId) => $"{eventId}{DeliverySeparator}{endpointId:N}";

    /// <summary>The event id the merchant sees (same for every endpoint, so they can de-duplicate).</summary>
    public static string RootEventId(string eventId)
    {
        var index = eventId.IndexOf(DeliverySeparator);
        return index < 0 ? eventId : eventId[..index];
    }

    /// <summary>Test or live, from the event payload's "livemode" flag (missing = live).</summary>
    public static bool IsSandboAllTechload(string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
        {
            return false;
        }

        try
        {
            return JsonNode.Parse(payloadJson) is JsonObject obj &&
                   obj.TryGetPropertyValue("livemode", out var live) &&
                   live is JsonValue value && value.TryGetValue(out bool isLive) && !isLive;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
