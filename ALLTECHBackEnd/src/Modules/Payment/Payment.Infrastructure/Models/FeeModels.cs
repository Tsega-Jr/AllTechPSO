using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class FeePlan : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string Status { get; set; } = "active";
}

public class FeeRule : BaseEntity
{
    public Guid FeePlanId { get; set; }
    public string Name { get; set; } = string.Empty;
    /// <summary>percentage | fixed | blended | tiered</summary>
    public string FeeType { get; set; } = string.Empty;
    public string? PaymentMethod { get; set; }
    public string? Currency { get; set; }
    public int? PercentageBps { get; set; }
    public long? FixedAmount { get; set; }
    public long? MinFee { get; set; }
    public long? MaxFee { get; set; }
    public string? Tiers { get; set; }
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class MerchantFeeAssignment : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid FeePlanId { get; set; }
    public DateTime EffectiveFrom { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveTo { get; set; }
}

public class MerchantFeeInvoice : BaseEntity
{
    public string InvoiceNumber { get; set; } = string.Empty;
    public Guid MerchantId { get; set; }
    public Guid? SettlementBatchId { get; set; }
    public long FeeAmount { get; set; }
    public long VatAmount { get; set; }
    public long TotalAmount { get; set; }
    public string Currency { get; set; } = "ETB";
    /// <summary>draft | issued | paid | void</summary>
    public string Status { get; set; } = "issued";
    public DateTime IssuedAt { get; set; } = DateTime.UtcNow;
}
