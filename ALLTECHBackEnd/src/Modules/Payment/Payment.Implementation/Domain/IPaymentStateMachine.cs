using AllTech.Payments.Infrastructure.Enums.Transactions;
using AllTech.Payments.Infrastructure.Models.Transactions;

namespace AllTech.Payments.Implementation.Domain;

/// <summary>
/// Contract for validating and enforcing payment lifecycle transitions.
/// </summary>
public interface IPaymentStateMachine
{
    bool IsAllowedTransition(PaymentStatus current, PaymentStatus target);

    void EnsureCanTransition(PaymentStatus current, PaymentStatus target);

    void Transition(PaymentIntent intent, PaymentStatus target, string? reason = null);

    bool IsTerminal(PaymentStatus status);

    bool IsSettled(PaymentStatus status);
}
