using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Versioned configuration with maker-checker approval flow.
/// </summary>
public class ConfigurationVersion : BaseEntity
{
    public string ConfigKey { get; set; } = string.Empty;
    /// <summary>null = platform-level config</summary>
    public Guid? MerchantId { get; set; }
    public int Version { get; set; }
    /// <summary>JSON value.</summary>
    public string Value { get; set; } = "{}";
    /// <summary>draft | pending_approval | active | retired</summary>
    public string Status { get; set; } = "draft";
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public DateTime? EffectiveFromUtc { get; set; }
    public Guid? CreatedBy { get; set; }
}
