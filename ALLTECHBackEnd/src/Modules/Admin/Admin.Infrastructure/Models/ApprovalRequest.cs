using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Immutable proposal snapshot for every sensitive action (maker-checker).
/// Status flow: pending → approved | rejected | cancelled | expired
/// ExecutionState flow: not_started → applying → applied | failed | rejected_by_owner
/// </summary>
public class ApprovalRequest : BaseEntity
{
    /// <summary>Dotted action code, e.g. merchant.activate, refund.approve</summary>
    public string ActionType { get; set; } = string.Empty;
    public string TargetModule { get; set; } = string.Empty;
    public string TargetEntityType { get; set; } = string.Empty;
    public Guid? TargetEntityId { get; set; }

    /// <summary>Immutable JSON snapshot of the proposed change.</summary>
    public string ProposalJson { get; set; } = "{}";
    /// <summary>JSON snapshot of the entity state at proposal time.</summary>
    public string CurrentJson { get; set; } = "{}";

    /// <summary>low | medium | high | critical</summary>
    public string RiskLevel { get; set; } = "low";
    public long? AmountMinor { get; set; }
    public string? Currency { get; set; }

    public Guid RequestedBy { get; set; }
    public DateTime RequestedAtUtc { get; set; } = DateTime.UtcNow;
    public string Reason { get; set; } = string.Empty;

    /// <summary>Role names the requester held when the request was created (same-role checks).</summary>
    public List<string> RequestedByRoles { get; set; } = new();
    /// <summary>JSON snapshot of the ApprovalPolicy in force at creation time.</summary>
    public string? PolicySnapshot { get; set; }
    /// <summary>low | medium | high | critical</summary>
    public string Priority { get; set; } = "medium";

    /// <summary>pending | approved | rejected | cancelled | expired | changes_requested</summary>
    public string Status { get; set; } = "pending";
    public DateTime ExpiresAtUtc { get; set; }
    public int RequiredApprovals { get; set; } = 1;

    /// <summary>not_started | applying | applied | failed | rejected_by_owner</summary>
    public string ExecutionState { get; set; } = "not_started";
    public string? ExecutionRef { get; set; }
    public string? OwnerVersion { get; set; }
    public string? LastError { get; set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int RowVersion { get; set; }

    public ICollection<ApprovalDecision> Decisions { get; set; } = new List<ApprovalDecision>();
}
