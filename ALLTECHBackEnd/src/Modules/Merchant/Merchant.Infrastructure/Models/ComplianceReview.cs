using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Compliance review history log for a merchant and/or an application.
/// </summary>
public class ComplianceReview : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? ApplicationId { get; set; }
    public Guid? ReviewerUserId { get; set; }
    public ComplianceReviewType ReviewType { get; set; } = ComplianceReviewType.Kyb;
    public ComplianceReviewOutcome? Outcome { get; set; }
    public string? Notes { get; set; }
}
