using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Regulatory audit trail for field-level modifications and security-sensitive events
/// on a merchant account (e.g. contact updates, settlement bank holds, KYC submissions).
/// </summary>
public class MerchantAuditLog : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? ActorUserId { get; set; }
    public string ActorEmail { get; set; } = string.Empty;
    public string ActionType { get; set; } = string.Empty;
    public string FieldName { get; set; } = string.Empty;
    public string? OldValue { get; set; }
    public string? NewValue { get; set; }
    public string? IpAddress { get; set; }
    public string? Reason { get; set; }

    public Merchant? Merchant { get; set; }
}
