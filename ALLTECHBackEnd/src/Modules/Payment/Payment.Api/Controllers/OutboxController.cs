using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route(ApiRoutes.Payments + "/outbox")]
public class OutboxController : BaseApiController
{
    private readonly IOutboxService _outboxService;

    public OutboxController(IOutboxService outboxService)
    {
        _outboxService = outboxService;
    }

    /// <summary>
    /// Retrieves recent outbox messages filtered by merchant or status.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.view")]
    [HttpGet("messages")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<OutboxMessage>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMessages(
        [FromQuery] Guid? merchantId,
        [FromQuery] string? status,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var messages = await _outboxService.GetRecentMessagesAsync(
            merchantId, status, limit, cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<OutboxMessage>>.Ok(messages));
    }

    /// <summary>
    /// Manually triggers immediate retry of a failed or dead outbox event.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("messages/{id:guid}/retry")]
    [ProducesResponseType(typeof(ApiResponse<OutboxMessage>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RetryMessage(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var message = await _outboxService.RetryMessageAsync(id, cancellationToken);
        if (message == null)
        {
            return NotFound(ApiResponse<OutboxMessage>.Fail(
                "outbox.not_found", $"Outbox message '{id}' was not found."));
        }

        return Ok(ApiResponse<OutboxMessage>.Ok(message));
    }
}
