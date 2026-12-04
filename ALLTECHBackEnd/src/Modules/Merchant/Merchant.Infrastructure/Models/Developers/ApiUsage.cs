using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class ApiUsage : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public Guid ApiKeyId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public DateOnly UsageDate { get; set; }
    public long RequestCount { get; set; }
    public long SuccessCount { get; set; }
    public long FailedCount { get; set; }
    public long RateLimitEventCount { get; set; }
}