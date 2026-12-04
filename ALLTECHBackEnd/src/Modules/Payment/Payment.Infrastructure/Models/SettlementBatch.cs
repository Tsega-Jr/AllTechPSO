using AllTech.Payments.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

/// <summary>
/// Groups payment attempts that completed successfully within a settlement window.
/// One batch is created per merchant per nightly settlement run.
/// </summary>
public class SettlementBatch : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid MerchantId { get; set; }
    public string BatchReference { get; set; } = string.Empty;

    /// <summary>Inclusive start of the settlement window (UTC).</summary>
    public DateTime PeriodStartUtc { get; set; }

    /// <summary>Exclusive end of the settlement window (UTC).</summary>
    public DateTime PeriodEndUtc { get; set; }

    /// <summary>Sum of all settled payment amounts in minor units.</summary>
    public long GrossAmountMinorUnits { get; set; }

    /// <summary>Sum of AllTech platform fees deducted in minor units.</summary>
    public long FeeAmountMinorUnits { get; set; }

    /// <summary>Gross minus fees.</summary>
    public long NetAmountMinorUnits { get; set; }

    public string Currency { get; set; } = "ETB";

    public SettlementBatchStatus Status { get; set; } = SettlementBatchStatus.Pending;

    /// <summary>Number of payment attempts included in this batch.</summary>
    public int ItemCount { get; set; }

    public ICollection<SettlementBatchItem> Items { get; set; } = new List<SettlementBatchItem>();
}

public enum SettlementBatchStatus
{
    Pending = 1,
    Calculated = 2,
    Approved = 3,
    PaidOut = 4,
    Failed = 5
}
