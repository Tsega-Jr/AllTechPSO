using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class WebhookEndpoint : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public string Url { get; set; } = string.Empty;
    public string SecretHash { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
}