using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class LedgerAccount : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid? MerchantId { get; set; }
    /// <summary>merchant_balance | platform_fee | pending | reserve | payout | external | tax | suspense | commission | payout_clearing</summary>
    public string Type { get; set; } = string.Empty;
    public string Currency { get; set; } = "ETB";
    public string Name { get; set; } = string.Empty;
}

public class LedgerEntry : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid AccountId { get; set; }
    public Guid? TransactionId { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "ETB";
    public string? EntryType { get; set; }
    public string? Description { get; set; }
}

public class Payout : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid MerchantId { get; set; }
    public long Amount { get; set; }
    public string Currency { get; set; } = "ETB";
    /// <summary>pending | in_transit | paid | failed | canceled | returned | pending_approval</summary>
    public string Status { get; set; } = "pending";
    public string? DestinationType { get; set; }
    public string? DestinationRef { get; set; }
    public string? BankFileReference { get; set; }
    public DateTime? CutoffTime { get; set; }
    public bool ReservationReleased { get; set; }
    public bool RequiresComplianceHold { get; set; }
    public DateOnly? ArrivalDate { get; set; }
    public string? ProviderReference { get; set; }
    public string? FailureReason { get; set; }
    public string Metadata { get; set; } = "{}";

    /// <summary>Merchant-supplied key that makes a payout request safe to repeat (unique per merchant).</summary>
    public string? IdempotencyKey { get; set; }
    /// <summary>Hash of the request body. A repeated key with a different body is refused.</summary>
    public string? RequestHash { get; set; }
}

/// <summary>Represents an ingested provider settlement statement batch.</summary>
public class ReconciliationStatement : BaseEntity
{
    /// <summary>TELEBIRR | CBEBIRR | MPESA | AWASH | CYBERSOURCE</summary>
    public string ProviderCode { get; set; } = string.Empty;
    public Guid? MerchantId { get; set; }
    public string Currency { get; set; } = "ETB";
    public DateTime StatementDate { get; set; }
    public DateTime PeriodStart { get; set; }
    public DateTime PeriodEnd { get; set; }
    public long TotalAmountClaimed { get; set; }
    public long TotalFeesClaimed { get; set; }
    public int TotalLineItems { get; set; }
    /// <summary>pending | matched | partial | exception</summary>
    public string Status { get; set; } = "pending";
    public string? SourceReference { get; set; }
    public string? Notes { get; set; }
}

/// <summary>Represents a single line item from a provider settlement statement.</summary>
public class ReconciliationItem : BaseEntity
{
    public Guid StatementId { get; set; }
    public string ProviderCode { get; set; } = string.Empty;
    public Guid? MerchantId { get; set; }
    public string? ProviderTransactionId { get; set; }
    public string? ProviderReference { get; set; }
    public long ProviderAmount { get; set; }
    public long ProviderFee { get; set; }
    public string Currency { get; set; } = "ETB";
    public DateTime ProviderTransactionDate { get; set; }
    /// <summary>matched | unmatched | disputed | duplicate</summary>
    public string MatchStatus { get; set; } = "unmatched";
    public Guid? MatchedTransactionId { get; set; }
    public long? InternalAmount { get; set; }
    public long? AmountDiscrepancy { get; set; }
    public long? FeeDiscrepancy { get; set; }
    public string? DiscrepancyReason { get; set; }
    /// <summary>open | under_review | resolved | escalated</summary>
    public string? ExceptionStatus { get; set; }
    public string? Notes { get; set; }
}
