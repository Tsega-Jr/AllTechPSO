using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class RoutingRule : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public Guid? MerchantId { get; set; }
    public int Priority { get; set; } = 100;
    /// <summary>active | disabled</summary>
    public string Status { get; set; } = "active";
    /// <summary>priority | weighted | least_cost | success_rate</summary>
    public string Strategy { get; set; } = "priority";
    public string Conditions { get; set; } = "{}";
    public string ProviderOrder { get; set; } = "[]";
}
