using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Transaction and volume velocity limits configured for a merchant.
/// </summary>
public class MerchantLimit : BaseEntity
{
    public Guid MerchantId { get; set; }
    public MerchantLimitType LimitType { get; set; } = MerchantLimitType.PerTxn;
    public string Currency { get; set; } = "ETB";
    public long Amount { get; set; }
    public int? WindowSeconds { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public string? OverrideReason { get; set; }
    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveToUtc { get; set; }
}
