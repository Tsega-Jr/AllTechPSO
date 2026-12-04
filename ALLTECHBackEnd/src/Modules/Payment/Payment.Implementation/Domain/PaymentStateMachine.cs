using Microsoft.AspNetCore.Http;
using AllTech.Payments.Infrastructure.Enums.Transactions;
using AllTech.Payments.Infrastructure.Models.Transactions;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Domain;

/// <summary>
/// Strict forward-only state machine governing payment lifecycle transitions.
/// Prevents invalid transitions, retroactive state overrides, and state reversal.
/// </summary>
public class PaymentStateMachine : IPaymentStateMachine
{
    private static readonly Dictionary<PaymentStatus, HashSet<PaymentStatus>> AllowedTransitions = new()
    {
        [PaymentStatus.Created] = [
            PaymentStatus.Pending,
            PaymentStatus.RequiresAction,
            PaymentStatus.Canceled,
            PaymentStatus.Expired
        ],
        [PaymentStatus.RequiresAction] = [
            PaymentStatus.Pending,
            PaymentStatus.Failed,
            PaymentStatus.Canceled,
            PaymentStatus.Expired
        ],
        [PaymentStatus.Pending] = [
            PaymentStatus.Authorized,
            PaymentStatus.Captured,
            PaymentStatus.Failed,
            PaymentStatus.Canceled,
            PaymentStatus.Expired
        ],
        [PaymentStatus.Authorized] = [
            PaymentStatus.Captured,
            PaymentStatus.Canceled, // Void
            PaymentStatus.Expired
        ],
        [PaymentStatus.Captured] = [
            PaymentStatus.PartiallyRefunded,
            PaymentStatus.Refunded
        ],
        [PaymentStatus.PartiallyRefunded] = [
            PaymentStatus.PartiallyRefunded,
            PaymentStatus.Refunded
        ],
        [PaymentStatus.Failed] = [],
        [PaymentStatus.Canceled] = [],
        [PaymentStatus.Expired] = [],
        [PaymentStatus.Refunded] = []
    };

    public bool IsAllowedTransition(PaymentStatus current, PaymentStatus target)
    {
        // Identical state transition is considered an idempotent no-op.
        if (current == target)
        {
            return true;
        }

        return AllowedTransitions.TryGetValue(current, out var allowed) && allowed.Contains(target);
    }

    public void EnsureCanTransition(PaymentStatus current, PaymentStatus target)
    {
        if (current == target)
        {
            return;
        }

        if (!IsAllowedTransition(current, target))
        {
            throw new DomainException(
                StatusCodes.Status409Conflict,
                "payment.invalid_state_transition",
                $"Invalid payment status transition from '{current}' to '{target}'.");
        }
    }

    public void Transition(PaymentIntent intent, PaymentStatus target, string? reason = null)
    {
        ArgumentNullException.ThrowIfNull(intent);

        if (intent.Status == target)
        {
            return; // Idempotent no-op
        }

        EnsureCanTransition(intent.Status, target);

        intent.Status = target;
        intent.UpdatedAtUtc = DateTime.UtcNow;
    }

    public bool IsTerminal(PaymentStatus status) => status is
        PaymentStatus.Failed or
        PaymentStatus.Canceled or
        PaymentStatus.Expired or
        PaymentStatus.Refunded;

    public bool IsSettled(PaymentStatus status) => status is
        PaymentStatus.Captured or
        PaymentStatus.PartiallyRefunded or
        PaymentStatus.Refunded;
}
