using AllTech.Payments.Infrastructure.Enums.Providers;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class ProviderIntegration : BaseEntity
{
    public string ProviderCode { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public ProviderType ProviderType { get; set; }
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Inactive;
    public string? BaseUrl { get; set; }
    public bool IsConfigured { get; set; }
    public string? MetadataJson { get; set; }
}