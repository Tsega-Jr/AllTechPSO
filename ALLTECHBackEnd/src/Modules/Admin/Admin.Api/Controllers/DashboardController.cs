using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.AdminDashboard)]
public class DashboardController(IDashboardService dashboard) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("dashboard.view")]
    public async Task<ActionResult<ApiResponse<DashboardOverviewDto>>> Overview(CancellationToken ct)
    {
        var result = await dashboard.GetOverviewAsync(CanViewPayments(), ct);
        return Ok(ApiResponse<DashboardOverviewDto>.Ok(result));
    }

    [HttpGet("trends")]
    [RequiresPermission("dashboard.view")]
    public async Task<ActionResult<ApiResponse<DashboardTrendsDto>>> Trends([FromQuery] int days, CancellationToken ct)
    {
        if (days is not (7 or 30))
            throw new DomainException(400, "dashboard.invalid_range", "days must be 7 or 30.");

        var result = await dashboard.GetTrendsAsync(days, CanViewPayments(), ct);
        return Ok(ApiResponse<DashboardTrendsDto>.Ok(result));
    }

    [HttpGet("provider-health")]
    [RequiresPermission("dashboard.view")]
    public async Task<ActionResult<ApiResponse<DashboardSection<IReadOnlyList<ProviderHealthDto>>>>> ProviderHealth(
        CancellationToken ct)
    {
        var result = await dashboard.GetProviderHealthAsync(CanViewPayments(), ct);
        return Ok(ApiResponse<DashboardSection<IReadOnlyList<ProviderHealthDto>>>.Ok(result));
    }

    [HttpGet("work-queue")]
    [RequiresPermission("dashboard.view")]
    public async Task<ActionResult<ApiResponse<DashboardSection<WorkQueueDto>>>> WorkQueue(CancellationToken ct)
    {
        var result = await dashboard.GetWorkQueueAsync(ct);
        return Ok(ApiResponse<DashboardSection<WorkQueueDto>>.Ok(result));
    }

    private bool CanViewPayments()
        => User.Claims.Any(c =>
            c.Type.Equals(PermissionClaimHelper.ClaimType, StringComparison.OrdinalIgnoreCase) &&
            (c.Value.Equals("payments.view", StringComparison.OrdinalIgnoreCase)
             || c.Value.Equals("payments.manage", StringComparison.OrdinalIgnoreCase)));
}
