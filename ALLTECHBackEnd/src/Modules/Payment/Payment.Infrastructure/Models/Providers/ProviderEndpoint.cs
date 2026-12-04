using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class ProviderEndpoint : BaseEntity
{
    public Guid ProviderIntegrationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = "POST";
    public string Purpose { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
}