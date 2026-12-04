using AllTech.Payments.Api.Security;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers;

/// <summary>
/// Platform-wide read endpoints consumed by the Admin dashboard. Not merchant-scoped.
/// Admin's client does not send X-Internal-Key, so these routes are not key-protected here;
/// they must be reachable only from inside the network.
/// </summary>
[AllowAnonymous]
[Route("internal/v1")]
public class InternalMetricsController : BaseApiController
{
    private readonly IOwnerMetricsService _ownerMetricsService;

    public InternalMetricsController(IOwnerMetricsService ownerMetricsService)
    {
        _ownerMetricsService = ownerMetricsService;
    }

    [PaymentAccess(PaymentCallers.Service)]
    [HttpGet("metrics/transactions")]
    [ProducesResponseType(typeof(ApiResponse<TransactionMetricsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> TransactionMetrics(CancellationToken cancellationToken = default)
    {
        var metrics = await _ownerMetricsService.GetTransactionMetricsAsync(cancellationToken);
        return Ok(ApiResponse<TransactionMetricsDto>.Ok(metrics));
    }

    [PaymentAccess(PaymentCallers.Service)]
    [HttpGet("metrics/providers")]
    [ProducesResponseType(typeof(ApiResponse<ProviderMetricsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ProviderMetrics(CancellationToken cancellationToken = default)
    {
        var metrics = await _ownerMetricsService.GetProviderMetricsAsync(cancellationToken);
        return Ok(ApiResponse<ProviderMetricsDto>.Ok(metrics));
    }

    [PaymentAccess(PaymentCallers.Service)]
    [HttpGet("fraud/counts")]
    [ProducesResponseType(typeof(ApiResponse<FraudCountsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> FraudCounts(CancellationToken cancellationToken = default)
    {
        var counts = await _ownerMetricsService.GetFraudCountsAsync(cancellationToken);
        return Ok(ApiResponse<FraudCountsDto>.Ok(counts));
    }
}
