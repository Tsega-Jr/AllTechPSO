namespace AllTech.Payments.Implementation.Providers.DTOs;

public record CreatePaymentRequestDto
{
    public long AmountMinorUnits { get; init; }
    public string Currency { get; init; } = "ETB";
    public string PaymentReference { get; init; } = string.Empty;
    public string AppId { get; init; } = string.Empty;
    public string NotifyUrl { get; init; } = string.Empty;
    public string ReturnUrl { get; init; } = string.Empty;
    public string MerchantName { get; init; } = string.Empty;
    public string? CustomerPhone { get; init; }

    /// <summary>
    /// True when the payment intent was created in sandbox (test key). Set by the
    /// payment service from the intent, never from the browser request. Enables
    /// simulated results for this payment only; live intents stay false.
    /// </summary>
    public bool IsSandbox { get; init; }
}

public record CreatePaymentResultDto
{
    public bool Success { get; init; }
    public string RedirectUrl { get; init; } = string.Empty;
    public string ProviderReference { get; init; } = string.Empty;
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
}

public record ProviderPaymentStatusDto
{
    public bool IsPaid { get; init; }
    public string ProviderReference { get; init; } = string.Empty;
    public long PaidAmountMinorUnits { get; init; }
    public string RawStatus { get; init; } = string.Empty;
}

public record ProviderEventDto
{
    public string TradeStatus { get; init; } = string.Empty;
    public string ProviderReference { get; init; } = string.Empty;
    public string OutOrderNo { get; init; } = string.Empty;
    public long AmountMinorUnits { get; init; }
    public string RawPayload { get; init; } = string.Empty;

    /// <summary>
    /// Whether the adapter checked the provider's signature. Defaults to Unverified, so an adapter
    /// that does not check is never mistaken for one that does.
    /// </summary>
    public AllTech.Payments.Implementation.Services.CallbackAuthenticity Authenticity { get; init; }
}
