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
public class MerchantCustomersController(IMerchantCustomerQueryService customerQueryService) : BaseApiController
{
    /// <summary>
    /// Lists distinct customers that have payment intents for one merchant.
    /// merchantId is required so this endpoint never returns cross-merchant data.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/customers")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<MerchantCustomerListItemDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> List(
        Guid merchantId,
        [FromQuery] string? search,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (merchantId == Guid.Empty)
        {
            return BadRequest(ApiResponse<PagedResult<MerchantCustomerListItemDto>>.Fail(
                "merchant.required", "merchantId is required."));
        }

        var result = await customerQueryService.ListCustomersAsync(
            new MerchantCustomerListQuery(merchantId, search, sortBy, sortDir, page, pageSize),
            cancellationToken);

        return Ok(ApiResponse<PagedResult<MerchantCustomerListItemDto>>.Ok(result));
    }
}
