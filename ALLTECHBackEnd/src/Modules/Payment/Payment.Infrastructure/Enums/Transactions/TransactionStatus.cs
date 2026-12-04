namespace AllTech.Payments.Infrastructure.Enums.Transactions;

/// <summary>
/// Status of an individual transaction attempt.
/// </summary>
public enum TransactionStatus
{
    /// <summary>Transaction is currently processing or awaiting provider response.</summary>
    Pending = 1,

    /// <summary>Transaction succeeded at the provider.</summary>
    Success = 2,

    /// <summary>Transaction failed or was rejected at the provider.</summary>
    Failed = 3,

    /// <summary>
    /// Transaction outcome is undetermined due to provider timeout or connection loss.
    /// Requires background query or reconciliation check.
    /// </summary>
    Unknown = 4
}
