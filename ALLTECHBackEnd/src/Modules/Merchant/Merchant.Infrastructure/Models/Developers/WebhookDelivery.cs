using AllTech.Merchants.Infrastructure.Enums.Developers;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class WebhookDelivery : BaseEntity
{
    public Guid WebhookEndpointId { get; set; }
    public WebhookEventType EventType { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public WebhookDeliveryStatus Status { get; set; } = WebhookDeliveryStatus.Queued;
    public int AttemptCount { get; set; }
    public string? PayloadJson { get; set; }
    public DateTime? NextRetryAtUtc { get; set; }
    public DateTime? CompletedAtUtc { get; set; }
}