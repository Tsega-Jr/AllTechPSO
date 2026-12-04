using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Configuration and credentials settings for merchant payment integration channels and webhooks.
/// </summary>
public class MerchantIntegration : BaseEntity
{
    public Guid MerchantId { get; set; }
    //public Merchant? Merchant { get; set; }

    public string DisplayName { get; set; } = string.Empty;
    public string IntegrationType { get; set; } = string.Empty;
    public AppEnvironment Environment { get; set; } = AppEnvironment.Development;
    public MerchantIntegrationStatus Status { get; set; } = MerchantIntegrationStatus.PendingConfiguration;
    public string? WebhookUrl { get; set; }
    public string? WebhookSecret { get; set; }
    public string? CallbackSuccessUrl { get; set; }
    public string? CallbackFailureUrl { get; set; }
    public string? CallbackCancelUrl { get; set; }
    public string? IpWhitelist { get; set; }
    public bool IsLive { get; set; }
    public string? MetadataJson { get; set; }
}
