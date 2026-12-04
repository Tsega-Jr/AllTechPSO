using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Enums;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class MerchantIntegration : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public AppEnvironment Environment { get; set; } = AppEnvironment.Development;
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Inactive;
    public string? PaymentMethods { get; set; }
}