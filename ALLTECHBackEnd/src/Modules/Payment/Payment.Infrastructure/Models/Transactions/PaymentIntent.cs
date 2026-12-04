using AllTech.Payments.Infrastructure.Enums.Transactions;
using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models.Transactions;

/// <summary>
/// Core aggregate root representing a merchant's payment request lifecycle.
/// </summary>
public class PaymentIntent : BaseEntity
{
    public Guid MerchantId { get; set; }

    public string? CustomerId { get; set; }

    /// <summary>Merchant-assigned unique reference/order ID.</summary>
    public string OrderReference { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>Total authorized or charged amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>ISO 4217 3-letter currency code (e.g. ETB, USD).</summary>
    public string Currency { get; set; } = Money.DefaultCurrency;

    /// <summary>Cumulative amount captured so far.</summary>
    public decimal AmountCaptured { get; set; }

    /// <summary>Cumulative amount refunded so far.</summary>
    public decimal AmountRefunded { get; set; }

    /// <summary>Current lifecycle status enforced by the state machine.</summary>
    public PaymentStatus Status { get; set; } = PaymentStatus.Created;

    /// <summary>Selected payment method identifier (e.g. TELEBIRR, MPESA, CBE_BIRR, CARD).</summary>
    public string PaymentMethod { get; set; } = string.Empty;

    /// <summary>Active provider code used to execute the transaction.</summary>
    public string ProviderCode { get; set; } = string.Empty;

    /// <summary>Secure random token used by client-side checkout to interact with this intent.</summary>
    public string ClientSecret { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }

    public string? CancelUrl { get; set; }

    public string? MetadataJson { get; set; }

    /// <summary>Expiration timestamp after which pending payment cannot be completed.</summary>
    public DateTime ExpiresAtUtc { get; set; }

    /// <summary>PostgreSQL system concurrency token (xmin).</summary>
    public uint Version { get; set; }

    /// <summary>Immutable transaction history for this intent.</summary>
    public ICollection<PaymentTransaction> Transactions { get; set; } = new List<PaymentTransaction>();
}
