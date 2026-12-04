namespace AllTech.Payments.Infrastructure.Enums.Transactions;

/// <summary>
/// Core payment lifecycle states for payment intents.
/// </summary>
public enum PaymentStatus
{
    /// <summary>Payment intent has been created, awaiting customer initiation or payment method selection.</summary>
    Created = 0,

    /// <summary>Payment submitted to provider or customer wallet; awaiting customer PIN or provider confirmation.</summary>
    Pending = 1,

    /// <summary>Customer action required (e.g. 3D Secure challenge, USSD prompt confirmation, OTP verification).</summary>
    RequiresAction = 2,

    /// <summary>Payment authorization held at the provider; awaiting explicit capture.</summary>
    Authorized = 3,

    /// <summary>Payment successfully captured and funds confirmed.</summary>
    Captured = 4,

    /// <summary>Payment failed due to customer decline, insufficient balance, invalid credentials, or provider error.</summary>
    Failed = 5,

    /// <summary>Payment was canceled or voided before capture.</summary>
    Canceled = 6,

    /// <summary>Payment timed out or expired before customer completion window.</summary>
    Expired = 7,

    /// <summary>Part of the captured payment has been refunded.</summary>
    PartiallyRefunded = 8,

    /// <summary>The full captured amount has been refunded.</summary>
    Refunded = 9
}
