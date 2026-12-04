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

[AllowAnonymous]
[Route(ApiRoutes.Payments)]
public class MerchantTransactionsController(IPaymentIntentService paymentIntentService) : BaseApiController
{
    /// <summary>
    /// Lists transactions (payment intents) for one merchant with paging, search, status, provider, and date filters.
    /// merchantId is taken from the route so this endpoint never returns cross-merchant data.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/transactions")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<PaymentIntentSummaryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        Guid merchantId,
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? search,
        [FromQuery] string? provider,
        [FromQuery] string? paymentMethod,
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

        var result = await paymentIntentService.ListIntentsAsync(
            new PaymentIntentListQuery(
                merchantId,
                status,
                from,
                to,
                search,
                page,
                pageSize,
                provider ?? paymentMethod,
                sortBy,
                sortDir),
            cancellationToken);

        return Ok(ApiResponse<PagedResult<PaymentIntentSummaryDto>>.Ok(result));
    }
}
