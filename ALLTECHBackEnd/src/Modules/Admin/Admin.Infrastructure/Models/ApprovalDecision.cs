using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Insert-only record of each approve / reject / cancel decision.
/// No UPDATE or DELETE grants should be given to the application user on this table.
/// </summary>
public class ApprovalDecision : BaseEntity
{
    public Guid ApprovalId { get; set; }
    public ApprovalRequest Approval { get; set; } = null!;

    public Guid DecidedBy { get; set; }
    /// <summary>approved | rejected | cancelled | changes_requested</summary>
    public string Decision { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public DateTime DecidedAtUtc { get; set; } = DateTime.UtcNow;
    public string? IpAddress { get; set; }
}
