using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route(ApiRoutes.Payments + "/payment-links")]
public class PaymentLinksController : BaseApiController
{
    private readonly IPaymentLinkService _paymentLinkService;

    public PaymentLinksController(IPaymentLinkService paymentLinkService)
    {
        _paymentLinkService = paymentLinkService;
    }

    /// <summary>
    /// Lists a merchant's payment links with pagination and optional status filter.
    /// Supported status values: active, disabled, expired.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<PaymentLinkDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> List(
        Guid merchantId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await _paymentLinkService.ListPagedAsync(merchantId, page, pageSize, status, cancellationToken);
        return Ok(ApiResponse<PagedResult<PaymentLinkDto>>.Ok(result));
    }

    /// <summary>
    /// Creates a basic or detailed payment link and sends SMS invites when provided.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.manage", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpPost("merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(
        Guid merchantId,
        [FromBody] CreatePaymentLinkRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var link = await _paymentLinkService.CreateAsync(merchantId, request, cancellationToken);
        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/{id:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(
        Guid merchantId,
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var link = await _paymentLinkService.GetAsync(merchantId, id, cancellationToken);
        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    /// <summary>
    /// Enables or disables a payment link. Historical intents are not affected.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.manage", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpPost("merchants/{merchantId:guid}/{id:guid}/status")]
    [ProducesResponseType(typeof(ApiResponse<PaymentLinkDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> SetStatus(
        Guid merchantId,
        Guid id,
        [FromBody] PaymentLinkStatusRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var link = await _paymentLinkService.SetStatusAsync(merchantId, id, request.Status, cancellationToken);
        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    /// <summary>
    /// Customer-facing: opens a public payment link and mints a PaymentIntent for its stored amount.
    /// </summary>
    [PaymentAccess(PaymentCallers.Public)]
    [HttpPost("{slug}/checkout")]
    [ProducesResponseType(typeof(ApiResponse<PaymentLinkCheckoutDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    public async Task<IActionResult> OpenCheckout(string slug, CancellationToken cancellationToken = default)
    {
        var checkout = await _paymentLinkService.OpenCheckoutAsync(slug, cancellationToken);
        return Ok(ApiResponse<PaymentLinkCheckoutDto>.Ok(checkout));
    }
}
