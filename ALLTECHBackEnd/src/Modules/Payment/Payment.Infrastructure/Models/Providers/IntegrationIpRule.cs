using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class IntegrationIpRule : BaseEntity
{
    public Guid MerchantIntegrationId { get; set; }
    public string IpCidr { get; set; } = string.Empty;
    public bool IsAllowlist { get; set; } = true;
    public bool IsActive { get; set; } = true;
}