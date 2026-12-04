using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers;

[Authorize]
[Route(ApiRoutes.Merchants)]
public class SettlementAccountsController(ISettlementAccountService settlementAccountService) : BaseApiController
{
    /// <summary>
    /// Retrieves the authenticated merchant's designated settlement (payout) bank account.
    /// </summary>
    [HttpGet("me/settlement-account/get")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<SettlementAccountDto?>>> Get(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var account = await settlementAccountService.GetAsync(userId, cancellationToken);
        return Ok(ApiResponse<SettlementAccountDto?>.Ok(account));
    }

    [HttpPut("me/settlement-account/update")]
    [RequiresPermission("merchant.settlement_account.manage")]
    public async Task<ActionResult<ApiResponse<SettlementAccountDto>>> Update(
        [FromBody] UpsertSettlementAccountRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var account = await settlementAccountService.UpdateAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<SettlementAccountDto>.Ok(account));
    }
}
