using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Transactional outbox: written in the same DB transaction as the approval decision,
/// dispatched by a background worker to the owning module's internal endpoint.
/// </summary>
public class AdminOutbox : BaseEntity
{
    public Guid ApprovalId { get; set; }
    public string TargetModule { get; set; } = string.Empty;
    /// <summary>Full internal endpoint path, e.g. /internal/v1/merchants/{id}/status</summary>
    public string Endpoint { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    /// <summary>Equals the ApprovalId — ensures idempotent delivery.</summary>
    public string IdempotencyKey { get; set; } = string.Empty;
    public int Attempts { get; set; }
    public DateTime NextAttemptAtUtc { get; set; } = DateTime.UtcNow;
    /// <summary>pending | processing | delivered | failed | dead</summary>
    public string Status { get; set; } = "pending";
    public string? LastError { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }
}
