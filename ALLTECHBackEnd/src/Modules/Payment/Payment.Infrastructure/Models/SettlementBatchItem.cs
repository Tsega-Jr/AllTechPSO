using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Links a single successful <see cref="PaymentAttempt"/> to its parent
/// <see cref="SettlementBatch"/>. Created by the nightly settlement job.
/// </summary>
public class SettlementBatchItem : BaseEntity
{
    public Guid SettlementBatchId { get; set; }
    public SettlementBatch? SettlementBatch { get; set; }

    public Guid PaymentAttemptId { get; set; }
    public PaymentAttempt? PaymentAttempt { get; set; }

    /// <summary>Original payment amount in minor units.</summary>
    public long AmountMinorUnits { get; set; }

    /// <summary>AllTech platform fee calculated for this item (minor units).</summary>
    public long FeeAmountMinorUnits { get; set; }

    public string Currency { get; set; } = "ETB";
}
