using AllTech.Merchants.Infrastructure.Enums.Developers;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class WebhookSubscription : BaseEntity
{
    public Guid WebhookEndpointId { get; set; }
    public WebhookEventType EventType { get; set; }
    public bool IsActive { get; set; } = true;
}