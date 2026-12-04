namespace AllTech.Payments.Implementation.DTOs;

public record CreatePaymentIntentRequestDto
{
    public Guid MerchantId { get; init; }
    public string? MerchantOrderId { get; init; }
    public string IdempotencyKey { get; init; } = string.Empty;
    public string? Description { get; init; }
    public long Amount { get; init; }
    public string Currency { get; init; } = "ETB";
    public string? PreferredProvider { get; init; }
    public string? ReturnUrl { get; init; }
    public string? CancelUrl { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerPhone { get; init; }
    public string? CustomerEmail { get; init; }
    public string? WebhookUrl { get; init; }
    public string? MerchantName { get; init; }
    public string? LogoUrl { get; init; }
    public string? PrimaryColor { get; init; }
    public string? AccentColor { get; init; }
    public string? SupportEmail { get; init; }
    public string? SupportPhone { get; init; }
}

public record MerchantBrandingDto
{
    public string BusinessName { get; init; } = string.Empty;
    public string? LogoUrl { get; init; }
    public string? PrimaryColor { get; init; }
    public string? AccentColor { get; init; }
    public string? SupportEmail { get; init; }
    public string? SupportPhone { get; init; }
    public bool IsVerified { get; init; } = true;
}

public record PaymentIntentDto
{
    /// <summary>True when created with a test (sandbox) key. Drives sandbox-only checkout actions.</summary>
    public bool IsSandbox { get; init; }

    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string? MerchantOrderId { get; init; }
    public string? OrderReference { get; init; }
    public string? Title { get; init; }
    public string? Description { get; init; }
    public long Amount { get; init; }
    public long AmountMinorUnits { get; init; }
    public string Currency { get; init; } = "ETB";
    public string Status { get; init; } = string.Empty;
    public string? ReturnUrl { get; init; }
    /// <summary>
    /// CHK-01-T04: merchant return URL with signed query params
    /// (paymentId, status, ts, sig = HMAC-SHA256 of "{paymentId}.{status}.{ts}").
    /// Populated only when the payment reached a terminal outcome and a return
    /// URL exists; merchants must verify the signature — never trust the client.
    /// </summary>
    public string? SignedReturnUrl { get; init; }
    public string? CheckoutUrl { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerPhone { get; init; }
    public string? CustomerEmail { get; init; }
    public string? MerchantName { get; init; }
    public MerchantBrandingDto? Branding { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? ExpiresAt { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
}

public record ProcessPaymentRequestDto
{
    public Guid IntentId { get; init; }
    public string ProviderCode { get; init; } = "TELEBIRR";
    public string? PayerPhone { get; init; }
    public string? PayerName { get; init; }
    public string? PayerEmail { get; init; }
}

public record ProcessPaymentResultDto
{
    public bool Success { get; init; }
    public string? RedirectUrl { get; init; }
    public string? AttemptReference { get; init; }
    public string? ErrorMessage { get; init; }
}

public record PaymentIntentSummaryDto
{
    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string? TransactionReference { get; init; }
    public string? OrderReference { get; init; }
    public string? Description { get; init; }
    /// <summary>Amount in minor units, matching the legacy PaymentIntent model.</summary>
    public long Amount { get; init; }
    public string Currency { get; init; } = "ETB";
    public string Status { get; init; } = string.Empty;
    public string? PaymentMethod { get; init; }
    public string? ProviderCode { get; init; }
    public string? PreferredProvider { get; init; }
    public string? CustomerName { get; init; }
    public string? CustomerEmailMasked { get; init; }
    public string? CustomerPhoneMasked { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
}

public record PaymentIntentListQuery(
    Guid MerchantId,
    string? Status,
    DateTime? From,
    DateTime? To,
    string? Search,
    int Page = 1,
    int PageSize = 20,
    string? Provider = null,
    string? SortBy = null,
    string? SortDir = null);
