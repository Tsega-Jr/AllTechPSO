using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class PaymentAttempt : BaseEntity
{
    /// <summary>True for test-key (sandbox) records. Sandbox and live data must never mix.</summary>
    public bool IsSandbox { get; set; }

    public Guid PaymentIntentId { get; set; }
    public PaymentIntent? PaymentIntent { get; set; }
    public Guid MerchantId { get; set; }
    public Guid? ProviderId { get; set; }
    public string? ProviderCode { get; set; }
    public Guid? PaymentMethodId { get; set; }
    public int AttemptNumber { get; set; } = 1;
    /// <summary>pending | requires_action | authorized | captured | succeeded | failed | canceled | timeout</summary>
    public string Status { get; set; } = "pending";
    public long Amount { get; set; }
    public long AmountMinorUnits { get => Amount; set => Amount = value; }
    public string Currency { get; set; } = "ETB";
    public string? ProviderReference { get; set; }
    public string? ProviderTransactionId { get => ProviderReference; set => ProviderReference = value; }
    public string? ProviderResponse { get; set; }
    public string? FailureCode { get; set; }
    public string? FailureMessage { get; set; }
    public Guid? ThreeDsSessionId { get; set; }
    public Guid? RiskDecisionId { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }
    public DateTime? CompletedAtUtc { get => CompletedAt; set => CompletedAt = value; }

    public string? PayerIdentifier { get; set; }
    public string? RedirectUrl { get; set; }
    public string? ErrorCode { get => FailureCode; set => FailureCode = value; }
    public string? ErrorMessage { get => FailureMessage; set => FailureMessage = value; }

    /// <summary>
    /// Set to true by the nightly settlement job once this attempt
    /// has been included in a SettlementBatch.
    /// </summary>
    public bool IsSettled { get; set; }
}
