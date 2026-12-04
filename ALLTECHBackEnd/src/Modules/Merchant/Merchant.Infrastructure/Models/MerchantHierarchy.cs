using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Defines hierarchical parent-child relationships between merchants (e.g. sub-merchant, marketplace, platform).
/// </summary>
public class MerchantHierarchy : BaseEntity
{
    public Guid ParentId { get; set; }
    public Guid ChildId { get; set; }
    public MerchantHierarchyRelationship Relationship { get; set; } = MerchantHierarchyRelationship.SubMerchant;
}
