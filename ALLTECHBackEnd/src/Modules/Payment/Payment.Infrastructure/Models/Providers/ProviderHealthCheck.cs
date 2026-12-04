using AllTech.Payments.Infrastructure.Enums.Providers;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class ProviderHealthCheck : BaseEntity
{
    public Guid ProviderIntegrationId { get; set; }
    public IntegrationStatus Status { get; set; } = IntegrationStatus.Inactive;
    public long? ResponseTimeMs { get; set; }
    public decimal SuccessRate { get; set; }
    public decimal FailureRate { get; set; }
    public decimal TimeoutRate { get; set; }
    public DateTime LastCheckedAtUtc { get; set; }
}