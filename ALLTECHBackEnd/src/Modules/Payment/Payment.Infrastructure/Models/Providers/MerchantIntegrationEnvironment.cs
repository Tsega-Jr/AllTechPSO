using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Enums;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class MerchantIntegrationEnvironment : BaseEntity
{
    public Guid MerchantIntegrationId { get; set; }
    public AppEnvironment Environment { get; set; }
    public string? EndpointBaseUrl { get; set; }
    public string? CallbackUrl { get; set; }
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Inactive;
}