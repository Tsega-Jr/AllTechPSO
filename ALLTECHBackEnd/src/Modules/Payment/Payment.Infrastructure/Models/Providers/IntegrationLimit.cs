using AllTech.Payments.Infrastructure.Enums.Providers;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class IntegrationLimit : BaseEntity
{
    public Guid MerchantIntegrationId { get; set; }
    public IntegrationLimitType LimitType { get; set; }
    public decimal Value { get; set; }
    public bool IsActive { get; set; } = true;
}