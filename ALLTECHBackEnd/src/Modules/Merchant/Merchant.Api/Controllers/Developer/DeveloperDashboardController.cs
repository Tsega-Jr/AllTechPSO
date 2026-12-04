using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Api.Controllers.Developer;

[Authorize]
[ApiController]
[Route("api/v1/merchants/me/developer-dashboard")]
public class DeveloperDashboardController(
    IDeveloperDashboardService developerDashboardService) : BaseApiController
{
    [HttpGet]
    [HttpGet("/api/v1/developer/dashboard")]
    [RequiresPermission("merchant.apilogs.view")]
    public async Task<ActionResult<ApiResponse<DeveloperDashboardDto>>> GetDashboard(
        [FromQuery] string? environment = null,
        CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var dashboard = await developerDashboardService.GetDashboardAsync(tenantUserId, environment, ct);
        return Ok(ApiResponse<DeveloperDashboardDto>.Ok(dashboard));
    }

    [HttpPost("simulate")]
    [HttpPost("/api/v1/developer/dashboard/simulate")]
    [RequiresPermission("merchant.sandbox.use")]
    public async Task<ActionResult<ApiResponse<DeveloperDashboardDto>>> SimulateCall(
        [FromBody] SimulateDeveloperCallRequest? request = null,
        CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await developerDashboardService.SimulateCallAsync(tenantUserId, request, ct);
        return Ok(ApiResponse<DeveloperDashboardDto>.Ok(result));
    }
}
