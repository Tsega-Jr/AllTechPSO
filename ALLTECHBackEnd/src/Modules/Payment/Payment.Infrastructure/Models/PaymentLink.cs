using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Merchant-created payment link. Customers open it by slug and a PaymentIntent is minted server-side.
/// </summary>
public class PaymentLink : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid MerchantId { get; set; }

    /// <summary>Public random identifier used in checkout URLs (e.g. pl_0123456789abcdef).</summary>
    public string Slug { get; set; } = string.Empty;

    /// <summary>basic | detailed</summary>
    public string Mode { get; set; } = "basic";

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? ItemType { get; set; }

    public string? ItemTypeOther { get; set; }

    /// <summary>Total amount in minor units. For detailed links this is the sum of the line items.</summary>
    public long Amount { get; set; }

    public string Currency { get; set; } = "ETB";

    /// <summary>active | disabled. "expired" is derived from ExpiresAtUtc, not stored.</summary>
    public string Status { get; set; } = "active";

    public DateTime? ExpiresAtUtc { get; set; }

    public int? MaxUses { get; set; }

    public int UsesCount { get; set; }

    public DateTime? LastUsedAtUtc { get; set; }

    public ICollection<PaymentLinkLineItem> LineItems { get; set; } = new List<PaymentLinkLineItem>();

    public ICollection<PaymentLinkInvite> Invites { get; set; } = new List<PaymentLinkInvite>();
}

public class PaymentLinkLineItem : BaseEntity
{
    public Guid PaymentLinkId { get; set; }

    public PaymentLink? PaymentLink { get; set; }

    public string Label { get; set; } = string.Empty;

    public long AmountMinorUnits { get; set; }

    public int Quantity { get; set; } = 1;
}

public class PaymentLinkInvite : BaseEntity
{
    public Guid PaymentLinkId { get; set; }

    public PaymentLink? PaymentLink { get; set; }

    public string? Name { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    /// <summary>pending | sent | failed</summary>
    public string Status { get; set; } = "pending";

    public string? Error { get; set; }

    public DateTime? SentAtUtc { get; set; }
}
