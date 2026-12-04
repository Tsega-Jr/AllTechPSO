namespace AllTech.Payments.Infrastructure.Enums.Transactions;

/// <summary>
/// Type of transactional operation executed against a provider.
/// </summary>
public enum TransactionType
{
    /// <summary>Direct charge combining authorization and immediate capture.</summary>
    Sale = 1,

    /// <summary>Pre-authorization reserving funds without capturing.</summary>
    Authorize = 2,

    /// <summary>Capture of previously authorized funds.</summary>
    Capture = 3,

    /// <summary>Cancellation of an uncaptured authorization.</summary>
    Void = 4,

    /// <summary>Return of previously captured funds to the customer.</summary>
    Refund = 5
}
