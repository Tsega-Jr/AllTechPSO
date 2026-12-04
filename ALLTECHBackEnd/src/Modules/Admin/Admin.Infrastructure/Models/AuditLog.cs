using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Central append-only audit projection. Written by Admin itself (AdminAuditWriter); no cross-module ingest endpoint is exposed.
/// No UPDATE or DELETE grants for the application user.
/// </summary>
public class AuditLog : BaseEntity
{
    /// <summary>Idempotency key — de-duplicates events from module outboxes.</summary>
    public Guid EventId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
    public string SourceModule { get; set; } = string.Empty;
    /// <summary>staff | merchant_user | system | provider</summary>
    public string ActorType { get; set; } = "staff";
    public Guid? ActorId { get; set; }
    public string? ActorName { get; set; }
    public string? ActorRoleSnapshot { get; set; }
    /// <summary>Dotted action code, e.g. merchant.suspend, user.login</summary>
    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public Guid? MerchantId { get; set; }
    /// <summary>success | denied | failed</summary>
    public string Outcome { get; set; } = "success";
    public string? ReasonText { get; set; }
    /// <summary>Masked JSON snapshot before the change.</summary>
    public string? Before { get; set; }
    /// <summary>Masked JSON snapshot after the change.</summary>
    public string? After { get; set; }
    public string? IpAddress { get; set; }
    public string? UserAgent { get; set; }
    public string? CorrelationId { get; set; }
    public Guid? ApprovalId { get; set; }
    /// <summary>SHA-256 tamper-evidence chain: hash = SHA256(prevHash + canonicalJson)</summary>
    public string? PrevHash { get; set; }
    public string? Hash { get; set; }
}
