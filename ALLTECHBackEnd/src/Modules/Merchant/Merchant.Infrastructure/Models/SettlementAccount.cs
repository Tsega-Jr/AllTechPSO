using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Designated commercial bank account that receives settlement payouts for a merchant.
/// One row per merchant; any change to the bank details re-enters the verification hold.
/// </summary>
public class SettlementAccount : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string ProviderCode { get; set; } = string.Empty;
    public string AccountNumber { get; set; } = string.Empty;
    public string AccountHolderName { get; set; } = string.Empty;
    public string Currency { get; set; } = "ETB";
    public SettlementAccountStatus Status { get; set; } = SettlementAccountStatus.PendingVerification;
    public DateTime? VerifiedAtUtc { get; set; }
    public DateTime? VerificationHoldExpiresAtUtc { get; set; }
    public Guid? ChangedByUserId { get; set; }

    public Merchant? Merchant { get; set; }
}
