namespace AllTech.Identity.Infrastructure.Models;

public class AuditLogEntry
{
    public long Id { get; set; }
    public Guid? MerchantId { get; set; }
    public Guid? ActorId { get; set; }
    public string? ActorEmail { get; set; }
    /// <summary>user | api_key | system | support</summary>
    public string? ActorType { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? ResourceType { get; set; }
    public Guid? ResourceId { get; set; }
    public string? OldValues { get; set; }  // JSON
    public string? NewValues { get; set; }  // JSON
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? CorrelationId { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
}