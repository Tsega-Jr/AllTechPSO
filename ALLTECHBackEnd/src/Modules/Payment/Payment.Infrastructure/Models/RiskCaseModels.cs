using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Represents a merchant-facing risk or dispute case linked to a payment or transaction.
/// Types: fraud | dispute | chargeback
/// Status: open | under_review | resolved | closed
/// </summary>
public class RiskCase : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? PaymentIntentId { get; set; }

    /// <summary>fraud | dispute | chargeback</summary>
    public string CaseType { get; set; } = "fraud";

    /// <summary>open | under_review | resolved | closed</summary>
    public string Status { get; set; } = "open";

    public string? Description { get; set; }
    public DateTime? DeadlineUtc { get; set; }
    public string? ResolutionNote { get; set; }
    public DateTime? ResolvedAtUtc { get; set; }

    public ICollection<RiskEvidence> Evidences { get; set; } = new List<RiskEvidence>();
}

/// <summary>
/// File evidence submitted by a merchant in response to a RiskCase.
/// Files are stored on the server filesystem under AllTech_EVIDENCE_PATH.
/// StoredPath is a server-side logical path and is never returned to clients.
/// </summary>
public class RiskEvidence : BaseEntity
{
    public Guid RiskCaseId { get; set; }
    public RiskCase? RiskCase { get; set; }

    public Guid SubmittedByMerchantId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string StoredPath { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long FileSizeBytes { get; set; }
    public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
}
