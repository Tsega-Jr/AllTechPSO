using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Core merchant account entity.
/// </summary>
public class Merchant : BaseEntity
{
    public Guid? OrganizationId { get; set; }
    public Guid? ParentMerchantId { get; set; }

    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    public string? TradingName { get; set; }
    public LegalEntityType LegalEntityType { get; set; } = LegalEntityType.PrivateLimitedCompany;
    public string? RegistrationNumber { get; set; }
    public string? BusinessSector { get; set; }
    public string? PhysicalAddress { get; set; }
    public MerchantStatus Status { get; set; } = MerchantStatus.Draft;
    public MerchantRiskTier RiskTier { get; set; } = MerchantRiskTier.Standard;
    public string? Mcc { get; set; }
    public string DefaultCurrency { get; set; } = "ETB";
    public string Country { get; set; } = "ET";
    public string SettlementCurrency { get; set; } = "ETB";
    public string? Website { get; set; }
    public string? SupportEmail { get; set; }
    public string? SupportPhone { get; set; }
    public string MetadataJson { get; set; } = "{}";
    public DateTime? ActivatedAtUtc { get; set; }
    public DateTime? SuspendedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }

    public ICollection<MerchantUser> Users { get; set; } = [];
    public ICollection<MerchantApplication> Applications { get; set; } = [];
    public ICollection<MerchantDocument> Documents { get; set; } = [];
    public ICollection<BeneficialOwner> BeneficialOwners { get; set; } = [];
    public ICollection<ComplianceReview> ComplianceReviews { get; set; } = [];
    public ICollection<MerchantLimit> Limits { get; set; } = [];
    public ICollection<MerchantIntegration> Integrations { get; set; } = [];
    public ICollection<Merchant> ChildMerchants { get; set; } = [];
    public ICollection<MerchantHierarchy> ChildHierarchies { get; set; } = [];
    public ICollection<MerchantHierarchy> ParentHierarchies { get; set; } = [];
    public ICollection<MerchantStatusHistory> StatusHistory { get; set; } = [];
    public ICollection<MerchantFeeInvoice> FeeInvoices { get; set; } = [];
}