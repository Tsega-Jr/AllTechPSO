using Microsoft.AspNetCore.Http;
using AllTech.Payments.Implementation.Domain;
using AllTech.Payments.Infrastructure.Enums.Transactions;
using AllTech.Payments.Infrastructure.Models.Transactions;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

public class PaymentStateMachineTests
{
    private readonly PaymentStateMachine _stateMachine = new();

    [Theory]
    [InlineData(PaymentStatus.Created, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Created, PaymentStatus.RequiresAction)]
    [InlineData(PaymentStatus.Created, PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Created, PaymentStatus.Expired)]
    [InlineData(PaymentStatus.RequiresAction, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.RequiresAction, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.RequiresAction, PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.RequiresAction, PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Authorized)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Pending, PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Authorized, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Authorized, PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Authorized, PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.PartiallyRefunded)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Refunded)]
    [InlineData(PaymentStatus.PartiallyRefunded, PaymentStatus.PartiallyRefunded)]
    [InlineData(PaymentStatus.PartiallyRefunded, PaymentStatus.Refunded)]
    public void ValidTransitions_AreAllowed(PaymentStatus current, PaymentStatus target)
    {
        Assert.True(_stateMachine.IsAllowedTransition(current, target));

        var intent = new PaymentIntent { Status = current };
        _stateMachine.Transition(intent, target);
        Assert.Equal(target, intent.Status);
    }

    [Theory]
    [InlineData(PaymentStatus.Created)]
    [InlineData(PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Authorized)]
    [InlineData(PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Refunded)]
    public void SameStateTransition_IsIdempotentNoOp(PaymentStatus status)
    {
        Assert.True(_stateMachine.IsAllowedTransition(status, status));

        var intent = new PaymentIntent { Status = status };
        _stateMachine.Transition(intent, status);
        Assert.Equal(status, intent.Status);
    }

    [Theory]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Created)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Authorized)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Failed)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Canceled)]
    [InlineData(PaymentStatus.Captured, PaymentStatus.Expired)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Failed, PaymentStatus.Pending)]
    [InlineData(PaymentStatus.Canceled, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Canceled, PaymentStatus.Authorized)]
    [InlineData(PaymentStatus.Expired, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Refunded, PaymentStatus.Captured)]
    [InlineData(PaymentStatus.Refunded, PaymentStatus.Pending)]
    public void InvalidTransitions_ThrowDomainException(PaymentStatus current, PaymentStatus target)
    {
        Assert.False(_stateMachine.IsAllowedTransition(current, target));

        var intent = new PaymentIntent { Status = current };
        var ex = Assert.Throws<DomainException>(() => _stateMachine.Transition(intent, target));

        Assert.Equal(StatusCodes.Status409Conflict, ex.StatusCode);
        Assert.Equal("payment.invalid_state_transition", ex.Code);
        Assert.Equal(current, intent.Status); // Status must remain unchanged
    }

    [Theory]
    [InlineData(PaymentStatus.Failed, true)]
    [InlineData(PaymentStatus.Canceled, true)]
    [InlineData(PaymentStatus.Expired, true)]
    [InlineData(PaymentStatus.Refunded, true)]
    [InlineData(PaymentStatus.Created, false)]
    [InlineData(PaymentStatus.Pending, false)]
    [InlineData(PaymentStatus.Authorized, false)]
    [InlineData(PaymentStatus.Captured, false)]
    [InlineData(PaymentStatus.PartiallyRefunded, false)]
    public void TerminalStates_EvaluatedCorrectly(PaymentStatus status, bool expectedTerminal)
    {
        Assert.Equal(expectedTerminal, _stateMachine.IsTerminal(status));
    }

    [Theory]
    [InlineData(PaymentStatus.Captured, true)]
    [InlineData(PaymentStatus.PartiallyRefunded, true)]
    [InlineData(PaymentStatus.Refunded, true)]
    [InlineData(PaymentStatus.Created, false)]
    [InlineData(PaymentStatus.Pending, false)]
    [InlineData(PaymentStatus.Authorized, false)]
    [InlineData(PaymentStatus.Failed, false)]
    [InlineData(PaymentStatus.Canceled, false)]
    [InlineData(PaymentStatus.Expired, false)]
    public void SettledStates_EvaluatedCorrectly(PaymentStatus status, bool expectedSettled)
    {
        Assert.Equal(expectedSettled, _stateMachine.IsSettled(status));
    }
}
