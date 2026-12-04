using AllTech.Payments.Api.Security;
using AllTech.Payments.Implementation.Security;
using System;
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
[Route(ApiRoutes.Payments + "/intents")]
public class PaymentIntentsController : BaseApiController
{
    private readonly IPaymentIntentService _paymentIntentService;

    public PaymentIntentsController(IPaymentIntentService paymentIntentService)
    {
        _paymentIntentService = paymentIntentService;
    }

    [PaymentAccess(PaymentCallers.Service | PaymentCallers.MerchantKey, Merchant = PaymentMerchantSource.CreateIntentBody)]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<PaymentIntentDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Create(
        [FromBody] CreatePaymentIntentRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await _paymentIntentService.CreateIntentAsync(request, cancellationToken);
        return Ok(ApiResponse<PaymentIntentDto>.Ok(result));
    }

    /// <summary>
    /// Lists payment intents for one merchant with optional filters and paging.
    /// Prefer GET /api/v1/payments/merchants/{merchantId}/transactions for the merchant-scoped path.
    /// merchantId is required so this endpoint never returns cross-merchant data.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<PaymentIntentSummaryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        [FromQuery] Guid merchantId,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? search,
        [FromQuery] string? provider,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (merchantId == Guid.Empty)
        {
            return BadRequest(ApiResponse<PagedResult<PaymentIntentSummaryDto>>.Fail(
                "merchant.required", "merchantId is required."));
        }

        var result = await _paymentIntentService.ListIntentsAsync(
            new PaymentIntentListQuery(merchantId, status, from, to, search, page, pageSize, provider, sortBy, sortDir),
            cancellationToken);

        return Ok(ApiResponse<PagedResult<PaymentIntentSummaryDto>>.Ok(result));
    }

    [PaymentAccess(PaymentCallers.Public | PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.IntentArgument, PublicTokenArgument = "id")]
    [HttpGet("{id}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentIntentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(
        string id,
        CancellationToken cancellationToken)
    {
        var intentId = ResolveIntentId(id);
        if (intentId == null)
        {
            return NotFound(ApiResponse<PaymentIntentDto>.Fail(
                "intent.not_found", "Payment intent was not found."));
        }

        var result = await _paymentIntentService.GetIntentByIdAsync(intentId.Value, cancellationToken);
        if (result == null)
        {
            return NotFound(ApiResponse<PaymentIntentDto>.Fail(
                "intent.not_found", $"Payment intent '{id}' was not found."));
        }

        return Ok(ApiResponse<PaymentIntentDto>.Ok(result));
    }

    [PaymentAccess(PaymentCallers.Public | PaymentCallers.Service | PaymentCallers.MerchantKey, Merchant = PaymentMerchantSource.IntentArgument, PublicTokenArgument = "id")]
    [HttpPost("{id}/pay")]
    [ProducesResponseType(typeof(ApiResponse<ProcessPaymentResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Pay(
        string id,
        [FromBody] ProcessPaymentRequestDto request,
        CancellationToken cancellationToken)
    {
        var intentId = ResolveIntentId(id);
        if (intentId == null)
        {
            return NotFound(ApiResponse<ProcessPaymentResultDto>.Fail(
                "intent.not_found", "Payment intent was not found."));
        }

        var processRequest = request with { IntentId = intentId.Value };
        var result = await _paymentIntentService.ProcessPaymentAsync(
            processRequest, cancellationToken);

        return Ok(ApiResponse<ProcessPaymentResultDto>.Ok(result));
    }

    /// <summary>
    /// Sandbox-only: marks a test-key intent as succeeded (simulated approval).
    /// Live intents are refused with 403.
    /// </summary>
    [PaymentAccess(PaymentCallers.Public | PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.manage", Merchant = PaymentMerchantSource.IntentArgument, PublicTokenArgument = "id")]
    [HttpPost("{id}/simulate-success")]
    [ProducesResponseType(typeof(ApiResponse<PaymentIntentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> SimulateSuccess(
        string id,
        CancellationToken cancellationToken)
    {
        var intentId = ResolveIntentId(id);
        if (intentId == null)
        {
            return NotFound(ApiResponse<PaymentIntentDto>.Fail(
                "intent.not_found", "Payment intent was not found."));
        }

        var result = await _paymentIntentService.SimulateSucceedAsync(intentId.Value, cancellationToken);
        return Ok(ApiResponse<PaymentIntentDto>.Ok(result));
    }

    /// <summary>
    /// Previously marked any intent as paid without authentication. Now restricted to
    /// sandbox intents; live intents are refused with 403.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.manage", Merchant = PaymentMerchantSource.IntentArgument)]
    [HttpPost("{id:guid}/confirm")]
    [ProducesResponseType(typeof(ApiResponse<PaymentIntentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Confirm(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _paymentIntentService.SimulateSucceedAsync(id, cancellationToken);
        return Ok(ApiResponse<PaymentIntentDto>.Ok(result));
    }

    /// <summary>
    /// Checkout links carry an encrypted token. Raw intent IDs are still accepted so
    /// existing API clients keep working.
    /// </summary>
    private static Guid? ResolveIntentId(string id) =>
        Guid.TryParse(id, out var raw) ? raw : CheckoutLinkCipher.TryDecrypt(id);
}
