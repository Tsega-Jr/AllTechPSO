namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Regulatory audit trail for merchant status transitions.
/// </summary>
public class MerchantStatusHistory
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid MerchantId { get; set; }
    public string? OldStatus { get; set; }
    public string NewStatus { get; set; } = string.Empty;
    public Guid ChangedBy { get; set; }
    public string? Reason { get; set; }
    public string? Notes { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Merchant? Merchant { get; set; }
}
