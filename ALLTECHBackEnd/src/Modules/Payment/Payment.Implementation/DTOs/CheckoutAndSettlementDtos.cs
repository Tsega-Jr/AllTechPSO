using System;
using AllTech.Payments.Infrastructure.Enums;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.DTOs;

// ── Checkout Session DTOs ────────────────────────────────────────────────

public record CreateCheckoutSessionRequestDto
{
    /// <summary>The payment intent to wrap in a session.</summary>
    public Guid PaymentIntentId { get; init; }

    /// <summary>Optional merchant branding JSON (logo URL, primary color, etc.).</summary>
    public string? BrandingJson { get; init; }

    /// <summary>Session TTL in minutes (default 30, max 60).</summary>
    public int ExpirationMinutes { get; init; } = 30;
}

public record CheckoutSessionDto
{
    public Guid Id { get; init; }
    public string Token { get; init; } = string.Empty;
    public Guid PaymentIntentId { get; init; }
    public CheckoutSessionStatus Status { get; init; }
    public DateTime ExpiresAtUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }

    /// <summary>The full URL the customer should be redirected to.</summary>
    public string CheckoutUrl { get; init; } = string.Empty;

    // Flattened intent fields for the checkout UI
    public string Title { get; init; } = string.Empty;
    public long AmountMinorUnits { get; init; }
    public string Currency { get; init; } = "ETB";
    public PaymentIntentStatus IntentStatus { get; init; }
}

// ── Settlement DTOs ──────────────────────────────────────────────────────

public record SettlementBatchDto
{
    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string BatchReference { get; init; } = string.Empty;
    public DateTime PeriodStartUtc { get; init; }
    public DateTime PeriodEndUtc { get; init; }
    public long GrossAmountMinorUnits { get; init; }
    public long FeeAmountMinorUnits { get; init; }
    public long NetAmountMinorUnits { get; init; }
    public string Currency { get; init; } = "ETB";
    public int ItemCount { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

// ── Webhook DTOs ─────────────────────────────────────────────────────────

public record WebhookPayloadDto
{
    public string EventType { get; init; } = string.Empty;
    public Guid PaymentIntentId { get; init; }
    public string Status { get; init; } = string.Empty;
    public long AmountMinorUnits { get; init; }
    public string Currency { get; init; } = "ETB";
    public string? ProviderCode { get; init; }
    public string? ProviderReference { get; init; }
    public string? MerchantOrderId { get; init; }
    public DateTime OccurredAtUtc { get; init; }
}
