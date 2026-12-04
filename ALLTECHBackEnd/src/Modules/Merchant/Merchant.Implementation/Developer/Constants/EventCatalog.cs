using System;
using System.Collections.Generic;
using System.Linq;
using AllTech.Merchants.Infrastructure.Enums.Developers;

namespace AllTech.Merchants.Implementation.Developer.Constants;

/// <summary>
/// Central definition of supported webhook event types and schemas across AllTech.
/// Satisfies DEV-02-T03: Event Subscriptions.
/// </summary>
public static class EventCatalog
{
    // The 4 Core Events Required by DEV-02-T03
    public const string PaymentSucceeded = "payment.succeeded";
    public const string PaymentFailed = "payment.failed";
    public const string PaymentExpired = "payment.expired";
    public const string RefundCompleted = "refund.completed";
    public const string SettlementPaid = "settlement.paid";

    // Optional lifecycle events for backwards compatibility
    public const string PaymentCreated = "payment.created";
    public const string RefundCreated = "refund.created";
    public const string RefundFailed = "refund.failed";

    /// <summary>
    /// Initial core event catalog specified in DEV-02-T03.
    /// </summary>
    public static readonly IReadOnlyList<string> CoreEvents =
    [
        PaymentSucceeded,
        PaymentFailed,
        RefundCompleted,
        SettlementPaid
    ];

    /// <summary>
    /// All event names currently recognized by the system.
    /// </summary>
    public static readonly IReadOnlyList<string> All =
    [
        PaymentCreated,
        PaymentSucceeded,
        PaymentFailed,
        PaymentExpired,
        RefundCreated,
        RefundCompleted,
        SettlementPaid,
        RefundFailed
    ];

    /// <summary>
    /// Validates whether the supplied event code is supported by the EventCatalog.
    /// </summary>
    public static bool IsValid(string eventType)
    {
        if (string.IsNullOrWhiteSpace(eventType)) return false;
        var normalized = Normalize(eventType);
        return All.Contains(normalized, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Normalizes incoming event names across dot notation, kebab-case, and enum names.
    /// e.g. "PaymentSucceeded", "payment.succeeded", "payment_succeeded" -> "payment.succeeded".
    /// </summary>
    public static string Normalize(string eventName)
    {
        if (string.IsNullOrWhiteSpace(eventName)) return string.Empty;

        var clean = eventName.Trim();

        if (clean.Equals(PaymentSucceeded, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("PaymentSucceeded", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("payment_succeeded", StringComparison.OrdinalIgnoreCase))
            return PaymentSucceeded;

        if (clean.Equals(PaymentFailed, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("PaymentFailed", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("payment_failed", StringComparison.OrdinalIgnoreCase))
            return PaymentFailed;

        if (clean.Equals(RefundCompleted, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("RefundCompleted", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("refund_completed", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("RefundSucceeded", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("refund.succeeded", StringComparison.OrdinalIgnoreCase))
            return RefundCompleted;

        if (clean.Equals(SettlementPaid, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("SettlementPaid", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("settlement_paid", StringComparison.OrdinalIgnoreCase))
            return SettlementPaid;

        if (clean.Equals(PaymentExpired, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("PaymentExpired", StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("payment_expired", StringComparison.OrdinalIgnoreCase))
            return PaymentExpired;

        if (clean.Equals(PaymentCreated, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("PaymentCreated", StringComparison.OrdinalIgnoreCase))
            return PaymentCreated;

        if (clean.Equals(RefundCreated, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("RefundCreated", StringComparison.OrdinalIgnoreCase))
            return RefundCreated;

        if (clean.Equals(RefundFailed, StringComparison.OrdinalIgnoreCase) ||
            clean.Equals("RefundFailed", StringComparison.OrdinalIgnoreCase))
            return RefundFailed;

        return clean.ToLowerInvariant();
    }

    /// <summary>
    /// Maps a normalized event code to its corresponding WebhookEventType enum.
    /// </summary>
    public static bool TryMapToEnum(string eventName, out WebhookEventType eventType)
    {
        var normalized = Normalize(eventName);
        switch (normalized)
        {
            case PaymentSucceeded:
                eventType = WebhookEventType.PaymentSucceeded;
                return true;
            case PaymentFailed:
                eventType = WebhookEventType.PaymentFailed;
                return true;
            case RefundCompleted:
                eventType = WebhookEventType.RefundCompleted;
                return true;
            case SettlementPaid:
                eventType = WebhookEventType.SettlementPaid;
                return true;
            case PaymentExpired:
                eventType = WebhookEventType.PaymentExpired;
                return true;
            case PaymentCreated:
                eventType = WebhookEventType.PaymentCreated;
                return true;
            case RefundCreated:
                eventType = WebhookEventType.RefundCreated;
                return true;
            case RefundFailed:
                eventType = WebhookEventType.RefundFailed;
                return true;
            default:
                return Enum.TryParse(eventName.Replace(".", "").Replace("_", ""), true, out eventType);
        }
    }

    /// <summary>
    /// Maps a WebhookEventType enum to its standardized dot-notation event code.
    /// </summary>
    public static string ToEventCode(WebhookEventType eventType)
    {
        return eventType switch
        {
            WebhookEventType.PaymentSucceeded => PaymentSucceeded,
            WebhookEventType.PaymentFailed => PaymentFailed,
            WebhookEventType.RefundCompleted => RefundCompleted,
            WebhookEventType.RefundSucceeded => RefundCompleted,
            WebhookEventType.SettlementPaid => SettlementPaid,
            WebhookEventType.PaymentExpired => PaymentExpired,
            WebhookEventType.PaymentCreated => PaymentCreated,
            WebhookEventType.RefundCreated => RefundCreated,
            WebhookEventType.RefundFailed => RefundFailed,
            _ => eventType.ToString().ToLowerInvariant()
        };
    }
}
