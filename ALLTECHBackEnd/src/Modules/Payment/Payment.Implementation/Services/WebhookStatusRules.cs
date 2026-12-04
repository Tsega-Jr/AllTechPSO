using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Pure classification of provider webhook trade statuses (PAY-02-T05 / AT-002).
/// Only an explicit final status may complete or fail a payment: PENDING,
/// UNKNOWN, missing, and unrecognized statuses are non-final and must leave
/// the payment open. Mirrors the D3 canonical-status seam — unknown maps to
/// UNKNOWN, never to a terminal state.
/// </summary>
public static class WebhookStatusRules
{
    public enum WebhookOutcome
    {
        Success,
        Pending,
        Failure
    }

    private static readonly HashSet<string> SuccessStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "COMPLETED", "SUCCESS", "SUCCEEDED", "PAID"
    };

    private static readonly HashSet<string> FailureStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "FAILED", "FAILURE", "DECLINED", "REJECTED", "ERROR",
        "CANCELLED", "CANCELED", "VOIDED", "REVERSED", "CLOSED",
        "EXPIRED", "TIMEOUT"
    };

    /// <summary>
    /// Classifies a raw provider trade status. Anything that is not an explicit
    /// success or failure — including empty, null, PENDING, PROCESSING,
    /// UNKNOWN, and unrecognized values — is Pending.
    /// </summary>
    public static WebhookOutcome Classify(string? tradeStatus)
    {
        var status = (tradeStatus ?? string.Empty).Trim();

        if (SuccessStatuses.Contains(status)) return WebhookOutcome.Success;
        if (FailureStatuses.Contains(status)) return WebhookOutcome.Failure;
        return WebhookOutcome.Pending;
    }

    /// <summary>True when the status can conclude the payment attempt.</summary>
    public static bool IsFinalOutcome(string? tradeStatus) =>
        Classify(tradeStatus) != WebhookOutcome.Pending;

    /// <summary>
    /// Applies a webhook outcome to the attempt and its intent. Pure — no
    /// database or I/O access — so the transition rules are unit-testable.
    /// A pending outcome never demotes an attempt or intent that already
    /// reached a final status (succeeded / failed for attempts, and
    /// succeeded / failed / expired / canceled / refunded for intents).
    /// </summary>
    public static void ApplyOutcome(PaymentAttempt attempt, PaymentIntent? intent, string? tradeStatus)
    {
        ArgumentNullException.ThrowIfNull(attempt);

        var outcome = Classify(tradeStatus);
        var now = DateTime.UtcNow;

        switch (outcome)
        {
            case WebhookOutcome.Success:
                attempt.Status = "succeeded";
                attempt.CompletedAt = now;
                if (intent != null) intent.Status = "succeeded";
                break;

            case WebhookOutcome.Pending:
                // AT-002 follow-up: a late pending webhook must not demote an
                // attempt that already reached a final status. Out-of-order
                // webhooks exist, so only non-final attempts are kept open.
                if (attempt.Status is not ("succeeded" or "failed"))
                {
                    attempt.Status = "pending";
                    attempt.CompletedAt = null;
                }
                if (intent != null && intent.Status is "created" or "pending" or "requires_action" or "authorized")
                {
                    intent.Status = "pending";
                }
                break;

            default:
                attempt.Status = "failed";
                attempt.CompletedAt = now;
                if (intent != null) intent.Status = "failed";
                break;
        }

        if (intent != null) intent.UpdatedAtUtc = now;
    }
}
