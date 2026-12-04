using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class IntegrationSecuritySetting : BaseEntity
{
    public Guid MerchantIntegrationId { get; set; }
    public bool RequiresIpWhitelist { get; set; }
    public bool WebhookSignatureEnabled { get; set; } = true;
    public bool ReplayProtectionEnabled { get; set; } = true;
    public bool RateLimitEnabled { get; set; } = true;
    public bool TlsRequired { get; set; } = true;
}