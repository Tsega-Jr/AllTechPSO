namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// DB-driven approval policy per action type. Replaces hardcoded thresholds.
/// </summary>
public class ApprovalPolicy
{
    public string ActionType { get; set; } = string.Empty;
    public string ProposerPermission { get; set; } = string.Empty;
    public string ApproverPermission { get; set; } = string.Empty;
    public int RequiredApprovals { get; set; } = 1;
    /// <summary>Amount in minor units above which RequiredApprovals increases to 2.</summary>
    public long? AmountThresholdMinor { get; set; }
    public int ExpiryHours { get; set; } = 72;
    public bool StepUpRequired { get; set; } = false;
    /// <summary>When true, approver must hold a different role than the proposer.</summary>
    public bool ForbiddenSameRole { get; set; } = false;

    public string? DisplayName { get; set; }
    /// <summary>Owning module the approved action executes in (admin, merchant, payment, …).</summary>
    public string? TargetModule { get; set; }
    public string? Description { get; set; }
    /// <summary>Inactive policies are ignored; requests fall back to the default rules.</summary>
    public bool IsActive { get; set; } = true;
    public DateTime? UpdatedAtUtc { get; set; }
    /// <summary>Null means the row is still the seeded default.</summary>
    public Guid? UpdatedBy { get; set; }
    public int RowVersion { get; set; }
}
