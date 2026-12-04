using AllTech.Shared.Models;

namespace AllTech.Identity.Infrastructure.Models;

public class Organization : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? LegalName { get; set; }
    /// <summary>active | suspended | closed</summary>
    public string Status { get; set; } = "active";
    public string? Country { get; set; }
    public string Metadata { get; set; } = "{}";
}
