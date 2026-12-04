using AllTech.Payments.Infrastructure.Enums.Transactions;
using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models.Transactions;

/// <summary>
/// Individual immutable transactional operation (attempt) against a payment provider.
/// </summary>
public class PaymentTransaction : BaseEntity
{
    public Guid PaymentIntentId { get; set; }

    public PaymentIntent? PaymentIntent { get; set; }

    /// <summary>Unique AllTech transaction reference (e.g. TXN-20261012-ABC123XYZ).</summary>
    public string TransactionReference { get; set; } = string.Empty;

    /// <summary>Provider-assigned transaction reference or receipt number.</summary>
    public string? ProviderReference { get; set; }

    /// <summary>Type of transaction operation executed.</summary>
    public TransactionType Type { get; set; }

    /// <summary>Execution outcome status.</summary>
    public TransactionStatus Status { get; set; } = TransactionStatus.Pending;

    /// <summary>Monetary amount of this transaction operation.</summary>
    public decimal Amount { get; set; }

    /// <summary>ISO 4217 3-letter currency code.</summary>
    public string Currency { get; set; } = Money.DefaultCurrency;

    /// <summary>Provider or gateway processing fee calculated for this transaction.</summary>
    public decimal FeeAmount { get; set; }

    /// <summary>Normalized error code if transaction failed.</summary>
    public string? ErrorCode { get; set; }

    /// <summary>Human-readable error explanation if transaction failed.</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>Sanitized payload sent to provider adapter.</summary>
    public string? RawRequestJson { get; set; }

    /// <summary>Sanitized response returned from provider adapter or webhook.</summary>
    public string? RawResponseJson { get; set; }

    /// <summary>Timestamp when provider confirmed final completion.</summary>
    public DateTime? ProcessedAtUtc { get; set; }
}
