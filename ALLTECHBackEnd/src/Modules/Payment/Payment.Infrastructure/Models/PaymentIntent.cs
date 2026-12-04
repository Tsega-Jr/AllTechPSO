using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class PaymentIntent : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid MerchantId { get; set; }
    public Guid? CustomerId { get; set; }
    public long Amount { get; set; }
    public long AmountMinorUnits { get => Amount; set => Amount = value; }
    public string Currency { get; set; } = "ETB";
    /// <summary>created | pending | requires_action | authorized | captured | succeeded | failed | canceled | expired | refunded | partially_refunded | disputed | settled</summary>
    public string Status { get; set; } = "created";
    public string? Description { get; set; }
    public string? Title { get => Description; set => Description = value; }
    public string? StatementDescriptor { get; set; }
    public string? MerchantOrderId { get; set; }
    public string? OrderReference { get => MerchantOrderId; set => MerchantOrderId = value; }
    public string? PreferredProvider { get; set; }
    public string? ReturnUrl { get; set; }
    public string? CancelUrl { get; set; }
    public string? CallbackUrl { get; set; }
    public string? IdempotencyKey { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string Metadata { get; set; } = "{}";
    /// <summary>Populated when this intent was created via a payment link checkout.</summary>
    public Guid? PaymentLinkId { get; set; }
    public ICollection<PaymentAttempt> Attempts { get; set; } = new List<PaymentAttempt>();
}
