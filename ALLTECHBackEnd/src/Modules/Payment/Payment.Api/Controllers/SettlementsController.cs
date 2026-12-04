using AllTech.Payments.Api.Security;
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
[Route(ApiRoutes.Payments + "/settlements")]
public class SettlementsController : BaseApiController
{
    private readonly ISettlementService _settlementService;

    public SettlementsController(ISettlementService settlementService)
    {
        _settlementService = settlementService;
    }

    /// <summary>
    /// Calculates merchant settleable funds up to a cutoff timestamp.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("merchants/{merchantId:guid}/calculate")]
    [ProducesResponseType(typeof(ApiResponse<SettlementCalculationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CalculateSettlement(
        Guid merchantId,
        [FromQuery] DateTime? cutoffTimeUtc = null,
        [FromQuery] string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var request = new SettlementCalculationRequestDto(merchantId, cutoffTimeUtc, currency);
        var result = await _settlementService.CalculateSettlementAsync(request, cancellationToken);
        return Ok(ApiResponse<SettlementCalculationResultDto>.Ok(result));
    }

    /// <summary>
    /// Returns paginated settlement batches for a merchant, newest first.
    /// Batches are created by the nightly settlement job.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.view")]
    [HttpGet("batches/merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<SettlementBatchDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBatches(
        Guid merchantId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _settlementService.GetMerchantBatchesAsync(merchantId, page, pageSize, cancellationToken);
        return Ok(ApiResponse<PagedResult<SettlementBatchDto>>.Ok(result));
    }
}

