using System.ComponentModel.DataAnnotations;

namespace AllTech.Admin.Implementation.Approvals.DTOs;

public record CreateApprovalRequest(
    string ActionType,
    string TargetModule,
    string TargetEntityType,
    Guid? TargetEntityId,
    string ProposalJson,
    string CurrentJson,
    string Reason,
    string RiskLevel = "low",
    long? AmountMinor = null,
    string? Currency = null
);

public record DecideApprovalRequest(
    string Reason,
    int RowVersion
);

/// <summary>
/// Whether enough active staff could approve under a proposed policy. Verdicts: ok, warning,
/// blocked, unknown_permission, unverified (Identity unreachable), forbidden (caller can't read
/// Identity's directory). Holds counts and role names only.
/// </summary>
public sealed record ApproverCapacityDto(
    string Verdict,
    int RequesterCount,
    int ApproverCount,
    int MinEligibleApprovers,
    int RequiredApprovals,
    IReadOnlyList<string> Messages)
{
    public const string Ok = "ok";
    public const string Warning = "warning";
    public const string Blocked = "blocked";
    public const string UnknownPermission = "unknown_permission";
    public const string Unverified = "unverified";
    public const string Forbidden = "forbidden";
}

/// <summary>
/// Roles and permissions of the caller: token claims on reads, Identity's live access on
/// writes. Used to enforce approval policies.
/// </summary>
public sealed record CallerContext(IReadOnlyCollection<string> Roles, IReadOnlyCollection<string> Permissions)
{
    public static CallerContext Empty { get; } = new(Array.Empty<string>(), Array.Empty<string>());

    public bool Has(string? permission) =>
        string.IsNullOrWhiteSpace(permission) ||
        Permissions.Any(p => p.Equals(permission, StringComparison.OrdinalIgnoreCase));
}

public record ApprovalFilter(
    string? Status = null,
    string? ActionType = null,
    Guid? RequestedBy = null,
    bool MineOnly = false,
    int Page = 1,
    int PageSize = 20,
    string? Module = null,
    string? RiskLevel = null,
    string? Priority = null,
    string? ActionTypePrefix = null,
    string? ExecutionState = null,
    string? Search = null,
    IReadOnlyList<Guid>? TargetEntityIds = null
);

public record ApprovalDecisionDto(
    Guid Id,
    Guid DecidedBy,
    string Decision,
    string? Reason,
    DateTime DecidedAtUtc
);

/// <summary>Policy rules that were in force when the request was created.</summary>
public record ApprovalPolicySnapshot(
    string ActionType,
    string? DisplayName,
    string ProposerPermission,
    string ApproverPermission,
    int RequiredApprovals,
    long? AmountThresholdMinor,
    int ExpiryHours,
    bool StepUpRequired,
    bool ForbiddenSameRole
);

public record ApprovalDto(
    Guid Id,
    string ActionType,
    string TargetModule,
    string TargetEntityType,
    Guid? TargetEntityId,
    string ProposalJson,
    string CurrentJson,
    string RiskLevel,
    long? AmountMinor,
    string? Currency,
    Guid RequestedBy,
    DateTime RequestedAtUtc,
    string Reason,
    string Status,
    DateTime ExpiresAtUtc,
    int RequiredApprovals,
    string ExecutionState,
    string? LastError,
    string? OwnerVersion,
    int RowVersion,
    IReadOnlyList<ApprovalDecisionDto> Decisions,
    string Priority = "medium",
    int ApprovedCount = 0,
    ApprovalPolicySnapshot? Policy = null,
    /// <summary>owner_dispatch | owner_sync | admin_local</summary>
    string ExecutionMode = "owner_dispatch",
    string? DispatchEndpoint = null
);

public record PagedApprovals(
    IReadOnlyList<ApprovalDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

public record ApprovalSummaryDto(
    int Pending,
    int Approved,
    int Rejected,
    int ChangesRequested,
    int Cancelled,
    int Expired,
    int ExecutionFailed,
    int Completed,
    int MyOpenRequests,
    int AwaitingMe = 0
);

// ── Policies ────────────────────────────────────────────────────────────────

public record ApprovalPolicyDto(
    string ActionType,
    string? DisplayName,
    string? TargetModule,
    string? Description,
    string ProposerPermission,
    string ApproverPermission,
    int RequiredApprovals,
    long? AmountThresholdMinor,
    int ExpiryHours,
    bool StepUpRequired,
    bool ForbiddenSameRole,
    bool IsActive,
    DateTime? UpdatedAtUtc,
    Guid? UpdatedBy,
    int RowVersion,
    Guid? PendingChangeApprovalId
);

public record ProposePolicyChangeRequest(
    [Required, MaxLength(128)] string ProposerPermission,
    [Required, MaxLength(128)] string ApproverPermission,
    [Range(1, 5, ErrorMessage = "Every maker-checker policy needs at least 1 approver (maximum 5).")] int RequiredApprovals,
    [Range(0, long.MaxValue)] long? AmountThresholdMinor,
    [Range(1, 720)] int ExpiryHours,
    bool StepUpRequired,
    bool ForbiddenSameRole,
    bool IsActive,
    [Required, MinLength(5), MaxLength(1000)] string Reason,
    int RowVersion
);

// ── Workflows ───────────────────────────────────────────────────────────────

public record WorkflowStepDto(string Name, string Owner, string Condition, string Kind);

public record WorkflowDto(
    string ActionType,
    string Name,
    string Module,
    string ExecutionMode,
    string? Endpoint,
    bool IsActive,
    IReadOnlyList<WorkflowStepDto> Steps
);

// ── Executions & failed operations ──────────────────────────────────────────

public record ExecutionDto(
    Guid ApprovalId,
    string ActionType,
    string Module,
    string ExecutionMode,
    string? Endpoint,
    string ExecutionState,
    string? OutboxStatus,
    int Attempts,
    DateTime? LastAttemptAtUtc,
    DateTime? NextAttemptAtUtc,
    string? LastError,
    string? OwnerVersion,
    DateTime? DecidedAtUtc
);

public record PagedExecutions(
    IReadOnlyList<ExecutionDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

public record FailedOperationDto(
    Guid Id,
    Guid ApprovalId,
    string ActionType,
    string Module,
    string? Endpoint,
    string Reason,
    int Attempts,
    DateTime? LastAttemptAtUtc,
    DateTime? NextAttemptAtUtc,
    /// <summary>failed | retrying | rejected_by_owner</summary>
    string Status,
    /// <summary>outbox | approval</summary>
    string Source,
    bool CanRetry
);

public record FailedOperationPayloadDto(
    Guid Id,
    Guid ApprovalId,
    string? Endpoint,
    string? IdempotencyKey,
    string PayloadJson
);
