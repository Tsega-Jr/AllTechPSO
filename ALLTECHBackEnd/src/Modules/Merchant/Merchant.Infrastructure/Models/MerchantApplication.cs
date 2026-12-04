using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Merchant onboarding and compliance application.
/// </summary>
public class MerchantApplication : BaseEntity
{
    public Guid MerchantId { get; set; }
    public MerchantApplicationType ApplicationType { get; set; } = MerchantApplicationType.New;
    public MerchantApplicationStatus Status { get; set; } = MerchantApplicationStatus.Draft;
    public DateTime? SubmittedAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public Guid? DecidedByUserId { get; set; }
    public string? DecisionReason { get; set; }
    public string MetadataJson { get; set; } = "{}";

    public ICollection<MerchantDocument> Documents { get; set; } = [];
    public ICollection<ComplianceReview> ComplianceReviews { get; set; } = [];
}
