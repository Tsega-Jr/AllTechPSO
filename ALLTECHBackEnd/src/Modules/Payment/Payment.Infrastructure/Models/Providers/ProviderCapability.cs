using AllTech.Payments.Infrastructure.Enums.Providers;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class ProviderCapability : BaseEntity
{
    public Guid ProviderIntegrationId { get; set; }
    public ProviderCapabilityType Capability { get; set; }
    public bool IsEnabled { get; set; }
    public string? Notes { get; set; }
}