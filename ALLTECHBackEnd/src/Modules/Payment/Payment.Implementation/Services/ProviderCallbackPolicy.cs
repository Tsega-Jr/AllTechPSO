using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Whether a provider callback is genuine. The callback endpoint is anonymous, so the body alone
/// must never be enough to mark money as moved.
/// </summary>
public enum CallbackAuthenticity
{
    /// <summary>The adapter could not check a signature (no key configured, or the provider is a stub).</summary>
    Unverified = 0,

    /// <summary>The provider's signature was checked and is valid.</summary>
    Verified = 1,

    /// <summary>A signature was checked and is wrong: the callback is forged or tampered with.</summary>
    Rejected = 2
}

/// <summary>
/// Pure rules for trusting provider callbacks (kept free of I/O so they are unit-testable).
/// <list type="bullet">
/// <item>A rejected signature is always refused.</item>
/// <item>A success whose amount differs from what the customer was asked to pay is refused.</item>
/// <item>A verified callback, or one for a sandbox attempt (test money only), is applied.</item>
/// <item>Otherwise a final status is applied only after the provider itself confirms it through a
/// status query, and only for providers whose query is real (<see cref="LiveQueryProviders"/>).
/// Stub providers can't be confirmed, so their unverified callbacks never finalize a live payment.</item>
/// </list>
/// </summary>
public static class ProviderCallbackPolicy
{
    /// <summary>Providers whose status query talks to the real provider. Stub adapters always answer "paid".</summary>
    public static readonly HashSet<string> LiveQueryProviders = new(StringComparer.OrdinalIgnoreCase) { "TELEBIRR" };

    public enum Decision
    {
        Apply,
        Refuse,
        ConfirmWithProvider
    }

    public static Decision Decide(
        CallbackAuthenticity authenticity,
        WebhookStatusRules.WebhookOutcome outcome,
        long expectedAmountMinorUnits,
        long reportedAmountMinorUnits,
        bool isSandbox)
    {
        if (authenticity == CallbackAuthenticity.Rejected)
        {
            return Decision.Refuse;
        }

        if (outcome == WebhookStatusRules.WebhookOutcome.Success &&
            !AmountMatches(expectedAmountMinorUnits, reportedAmountMinorUnits))
        {
            return Decision.Refuse;
        }

        // Pending never finalizes anything, so it needs no confirmation.
        if (outcome == WebhookStatusRules.WebhookOutcome.Pending ||
            authenticity == CallbackAuthenticity.Verified ||
            isSandbox)
        {
            return Decision.Apply;
        }

        return Decision.ConfirmWithProvider;
    }

    /// <summary>
    /// True when the provider's own status query backs the callback's final outcome:
    /// a success needs "paid" with a matching amount; a failure needs "not paid".
    /// </summary>
    public static bool ProviderConfirms(
        WebhookStatusRules.WebhookOutcome outcome,
        ProviderPaymentStatusDto status,
        long expectedAmountMinorUnits)
        => outcome == WebhookStatusRules.WebhookOutcome.Success
            ? status.IsPaid && AmountMatches(expectedAmountMinorUnits, status.PaidAmountMinorUnits)
            : !status.IsPaid;

    /// <summary>A reported amount of 0 means the provider did not say; any other value must match exactly.</summary>
    public static bool AmountMatches(long expectedMinorUnits, long reportedMinorUnits)
        => reportedMinorUnits <= 0 || reportedMinorUnits == expectedMinorUnits;
}
