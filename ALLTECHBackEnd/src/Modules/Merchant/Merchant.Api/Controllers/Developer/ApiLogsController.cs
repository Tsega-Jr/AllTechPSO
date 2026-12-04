using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers.Developer;

[Authorize]
[ApiController]
[Route("api/v1/merchants/me/api-logs")]
[Route(ApiRoutes.ApiLogs)]
public class ApiLogsController(IApiLogService apiLogService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("merchant.apilogs.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DeveloperApiCallDto>>>> List(
        [FromQuery] string? method = null,
        [FromQuery] int? statusCode = null,
        [FromQuery] string? environment = null,
        [FromQuery] int take = 50,
        CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var logs = await apiLogService.GetLogsAsync(tenantUserId, method, statusCode, environment, take, ct);
        return Ok(ApiResponse<IReadOnlyList<DeveloperApiCallDto>>.Ok(logs));
    }
}