using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Beneficial owner or major shareholder of a merchant entity for KYC/AML compliance.
/// </summary>
public class BeneficialOwner : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string FullName { get; set; } = string.Empty;
    public decimal? OwnershipPercentage { get; set; }
    public string? Nationality { get; set; }
    public string? IdType { get; set; }
    public string? IdNumberHash { get; set; }
    public DateTime? DateOfBirth { get; set; }
    public bool IsPep { get; set; }
    public DateTime? PepCheckedAtUtc { get; set; }
    public DateTime? PepReviewDueAtUtc { get; set; }
    public string MetadataJson { get; set; } = "{}";
}
