using AllTech.Payments.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// A short-lived token that wraps a <see cref="PaymentIntent"/>.
/// Merchants create a session via POST /checkout/sessions, then redirect
/// the customer to /checkout/{Token}. The checkout page resolves the
/// session to load the intent securely without exposing the raw IntentId.
/// </summary>
public class CheckoutSession : BaseEntity
{
    /// <summary>Cryptographically random URL-safe token (32 bytes, base64url).</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>The payment intent this session is tied to.</summary>
    public Guid PaymentIntentId { get; set; }
    public PaymentIntent? PaymentIntent { get; set; }

    /// <summary>Merchant branding / display customisation (JSON blob).</summary>
    public string? BrandingJson { get; set; }

    public CheckoutSessionStatus Status { get; set; } = CheckoutSessionStatus.Active;

    public DateTime ExpiresAtUtc { get; set; }
}

/// <summary>Lifecycle of a checkout session.</summary>
public enum CheckoutSessionStatus
{
    Active = 1,
    Completed = 2,
    Expired = 3,
    Cancelled = 4
}
