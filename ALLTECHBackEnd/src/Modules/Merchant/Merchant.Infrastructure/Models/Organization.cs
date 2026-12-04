using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Parent corporate enterprise or holding organization owning multiple merchants.
/// </summary>
public class Organization : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    public OrganizationStatus Status { get; set; } = OrganizationStatus.Active;
    public string? Country { get; set; }
    public string MetadataJson { get; set; } = "{}";

    public ICollection<Merchant> Merchants { get; set; } = [];
    public ICollection<MerchantUser> Users { get; set; } = [];
}
