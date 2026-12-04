using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class ApiRequestLog : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public Guid ApiKeyId { get; set; }
    public string Endpoint { get; set; } = string.Empty;
    public string HttpMethod { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public long ResponseTimeMs { get; set; }
    public string IpAddress { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
    public DateTime RequestedAtUtc { get; set; }
}