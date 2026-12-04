using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

public class FeatureFlag : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool DefaultEnabled { get; set; }
    public List<FeatureFlagOverride> Overrides { get; set; } = [];
}

public class FeatureFlagOverride : BaseEntity
{
    public Guid FlagId { get; set; }
    public FeatureFlag Flag { get; set; } = null!;
    /// <summary>null = platform-wide override</summary>
    public Guid? MerchantId { get; set; }
    public bool Enabled { get; set; }
    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime? EffectiveToUtc { get; set; }
    public Guid? CreatedBy { get; set; }
}
