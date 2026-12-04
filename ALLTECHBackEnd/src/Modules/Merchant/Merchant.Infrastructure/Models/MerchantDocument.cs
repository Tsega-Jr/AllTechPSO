using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// KYB and compliance document attached to a merchant and optionally an onboarding application.
/// </summary>
public class MerchantDocument : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? ApplicationId { get; set; }

    public string DocumentType { get; set; } = string.Empty;
    public string? FileName { get; set; }
    public string StorageRef { get; set; } = string.Empty;
    public string? MimeType { get; set; }
    public MerchantDocumentStatus Status { get; set; } = MerchantDocumentStatus.Pending;
    public DateTime? VerifiedAtUtc { get; set; }
    public Guid? VerifiedByUserId { get; set; }
    public DateTime? ExpiresAtUtc { get; set; }
    public string? Remark { get; set; }
    public string MetadataJson { get; set; } = "{}";
}
