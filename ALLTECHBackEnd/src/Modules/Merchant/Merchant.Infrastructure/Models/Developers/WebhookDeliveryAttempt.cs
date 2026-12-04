using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class WebhookDeliveryAttempt : BaseEntity
{
    public Guid WebhookDeliveryId { get; set; }
    public int AttemptNumber { get; set; }
    public bool IsSuccess { get; set; }
    public int? ResponseStatusCode { get; set; }
    public string? ResponseBodySummary { get; set; }
    public long? DurationMs { get; set; }
    public DateTime AttemptedAtUtc { get; set; }
}