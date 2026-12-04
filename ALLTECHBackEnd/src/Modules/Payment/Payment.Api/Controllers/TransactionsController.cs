using AllTech.Payments.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

/// <summary>
/// Transaction timeline API (PAY-01-T09): full append-only audit of how each
/// payment moved — every status transition with provider ref, actor, time and
/// payload hash.
/// </summary>
[AllowAnonymous]
[Route(ApiRoutes.Transactions)]
public class TransactionsController : BaseApiController
{
    private readonly ITransactionEventService _transactionEvents;

    public TransactionsController(ITransactionEventService transactionEvents)
    {
        _transactionEvents = transactionEvents;
    }

    /// <summary>
    /// Chronological event timeline for one payment intent (PAY-01-T09).
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.IntentArgument)]
    [HttpGet("{id:guid}/events")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TransactionEventDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEvents(
        Guid id,
        CancellationToken cancellationToken)
    {
        var timeline = await _transactionEvents.GetTimelineAsync(id, cancellationToken);

        if (timeline is null)
        {
            return NotFound(ApiResponse<IReadOnlyList<TransactionEventDto>>.Fail(
                "transaction.not_found",
                "Payment not found."));
        }

        return Ok(ApiResponse<IReadOnlyList<TransactionEventDto>>.Ok(timeline));
    }
}
