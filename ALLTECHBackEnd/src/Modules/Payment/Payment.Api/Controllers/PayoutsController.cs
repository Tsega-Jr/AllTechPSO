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
[Route(ApiRoutes.Payments + "/payouts")]
public class PayoutsController : BaseApiController
{
    private readonly IPayoutService _payoutService;

    public PayoutsController(IPayoutService payoutService)
    {
        _payoutService = payoutService;
    }

    /// <summary>
    /// Initiates a payout disbursement request for a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PayoutDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RequestPayout(
        Guid merchantId,
        [FromBody] CreatePayoutRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var finalRequest = request with { MerchantId = merchantId };
        var payout = await _payoutService.RequestPayoutAsync(finalRequest, cancellationToken);
        return Ok(ApiResponse<PayoutDto>.Ok(payout));
    }

    /// <summary>
    /// Gets all payout requests issued by a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "settlement.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<PayoutDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMerchantPayouts(
        Guid merchantId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var payouts = await _payoutService.GetMerchantPayoutsAsync(merchantId, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PayoutDto>>.Ok(payouts));
    }

    /// <summary>
    /// Retrieves a single payout by ID.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.view")]
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PayoutDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPayoutById(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var payout = await _payoutService.GetPayoutByIdAsync(id, cancellationToken);
        return Ok(ApiResponse<PayoutDto>.Ok(payout));
    }

    /// <summary>
    /// Approves and disburses a held or pending payout.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("{id:guid}/approve")]
    [ProducesResponseType(typeof(ApiResponse<PayoutDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ApprovePayout(
        Guid id,
        [FromQuery] string? approvedBy = null,
        CancellationToken cancellationToken = default)
    {
        var payout = await _payoutService.ApprovePayoutAsync(id, approvedBy, cancellationToken);
        return Ok(ApiResponse<PayoutDto>.Ok(payout));
    }

    /// <summary>
    /// Cancels a pending payout and releases any holds.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("{id:guid}/cancel")]
    [ProducesResponseType(typeof(ApiResponse<PayoutDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CancelPayout(
        Guid id,
        [FromQuery] string? reason = null,
        CancellationToken cancellationToken = default)
    {
        var payout = await _payoutService.CancelPayoutAsync(id, reason, cancellationToken);
        return Ok(ApiResponse<PayoutDto>.Ok(payout));
    }
}
