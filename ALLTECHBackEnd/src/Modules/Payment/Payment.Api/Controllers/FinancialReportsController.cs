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
[Route(ApiRoutes.Payments + "/reports")]
public class FinancialReportsController : BaseApiController
{
    private readonly IFinancialReportService _reportService;

    public FinancialReportsController(IFinancialReportService reportService)
    {
        _reportService = reportService;
    }

    /// <summary>
    /// Gets aggregated financial report metrics for a merchant over a date range.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/summary")]
    [ProducesResponseType(typeof(ApiResponse<MerchantFinancialSummaryDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSummary(
        Guid merchantId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken cancellationToken = default)
    {
        var summary = await _reportService.GetMerchantFinancialSummaryAsync(
            merchantId, from, to, cancellationToken);
        return Ok(ApiResponse<MerchantFinancialSummaryDto>.Ok(summary));
    }

    /// <summary>
    /// Gets provider volume breakdown and percentage market shares for a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/providers")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ProviderVolumeDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetProviderBreakdown(
        Guid merchantId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        CancellationToken cancellationToken = default)
    {
        var breakdown = await _reportService.GetProviderVolumeBreakdownAsync(
            merchantId, from, to, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ProviderVolumeDto>>.Ok(breakdown));
    }
}
