namespace AllTech.Shared.Enums;

public enum ApprovalStatus
{
    Pending = 0,
    Approved = 1,
    Rejected = 2,
    Cancelled = 3,
    Expired = 4
}

public enum ApprovalExecutionState
{
    NotStarted = 0,
    Applying = 1,
    Applied = 2,
    Failed = 3,
    RejectedByOwner = 4
}

public enum RiskLevel
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

public enum ApprovalDecisionType
{
    Approved = 0,
    Rejected = 1,
    Cancelled = 2
}
