using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Versioned configuration of transaction limits, currencies, payment methods, and fee plans for a merchant.
/// </summary>
public class MerchantSettings : BaseEntity
{
    public Guid MerchantId { get; set; }
    public decimal MaxPerTransaction { get; set; }
    public decimal DailyLimit { get; set; }
    public List<string> AllowedCurrencies { get; set; } = [];
    public List<string> EnabledPaymentMethods { get; set; } = [];
    public string FeePlanCode { get; set; } = string.Empty;
    public string? FeePlanName { get; set; }
    public int Version { get; set; } = 1;

    /// <summary>draft | pending_approval | active | retired</summary>
    public string Status { get; set; } = "active";

    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveToUtc { get; set; }

    public Guid? CreatedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public Guid? ApprovalRequestId { get; set; }
    public string? ChangeReason { get; set; }
}
