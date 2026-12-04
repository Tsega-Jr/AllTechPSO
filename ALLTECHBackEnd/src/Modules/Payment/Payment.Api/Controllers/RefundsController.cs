using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route(ApiRoutes.Payments)]
public class RefundsController : BaseApiController
{
    private readonly IRefundService _refundService;

    public RefundsController(IRefundService refundService)
    {
        _refundService = refundService;
    }

    /// <summary>
    /// Processes a partial or full refund for a captured payment intent.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.refund", Merchant = PaymentMerchantSource.IntentArgument)]
    [HttpPost("intents/{id:guid}/refunds")]
    [ProducesResponseType(typeof(ApiResponse<RefundDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRefund(
        Guid id,
        [FromBody] CreateRefundRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var finalRequest = request with { PaymentIntentId = id };
        var refund = await _refundService.CreateRefundAsync(finalRequest, cancellationToken);
        return Ok(ApiResponse<RefundDto>.Ok(refund));
    }

    /// <summary>
    /// Gets all refunds issued against a specific payment intent.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.IntentArgument)]
    [HttpGet("intents/{id:guid}/refunds")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RefundDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRefundsForIntent(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var refunds = await _refundService.GetRefundsForIntentAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RefundDto>>.Ok(refunds));
    }

    /// <summary>
    /// Gets all refunds issued for a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("refunds/merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RefundDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRefundsForMerchant(
        Guid merchantId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var refunds = await _refundService.GetRefundsForMerchantAsync(
            merchantId, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RefundDto>>.Ok(refunds));
    }
}
