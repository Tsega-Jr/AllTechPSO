using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class Transaction : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid MerchantId { get; set; }
    public Guid? PaymentIntentId { get; set; }
    public Guid? PaymentAttemptId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? PaymentMethodId { get; set; }
    /// <summary>charge | authorization | capture | void | refund | payout | adjustment</summary>
    public string Type { get; set; } = string.Empty;
    /// <summary>pending | requires_action | authorized | captured | succeeded | failed | canceled | refunded | partially_refunded</summary>
    public string Status { get; set; } = string.Empty;
    public long Amount { get; set; }
    public string Currency { get; set; } = "ETB";
    public long AmountRefunded { get; set; }
    public long FeeAmount { get; set; }
    public long TaxAmount { get; set; }
    /// <summary>Prevents duplicate ledger journals.</summary>
    public bool SettledToLedger { get; set; }
    /// <summary>Handles asynchronous B2C reversals.</summary>
    public DateTime? ReversedAt { get; set; }
    public string? Description { get; set; }
    public string? StatementDescriptor { get; set; }
    public string? FailureCode { get; set; }
    public string? FailureMessage { get; set; }
    public string? ProviderReference { get; set; }
    public string? IdempotencyKey { get; set; }
    public string Metadata { get; set; } = "{}";
    public DateTime? AuthorizedAt { get; set; }
    public DateTime? CapturedAt { get; set; }
}
