using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Identity.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.Audit)]
public class AuditLogsController(IAuditService auditService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("audit.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AuditLogDto>>>> List(
        [FromQuery][Range(1, int.MaxValue)] int page = 1,
        [FromQuery][Range(1, 100)] int pageSize = 30,
        [FromQuery][StringLength(100)] string? search = null,
        [FromQuery][StringLength(32)] string? actorType = null,
        [FromQuery][StringLength(60)] string? resourceType = null,
        [FromQuery][StringLength(60)] string? module = null,
        CancellationToken ct = default)
    {
        // frontend sends `module` — map it to resourceType filter
        var effectiveResourceType = resourceType ?? module;

        var result = await auditService.ListAsync(page, pageSize, search, actorType, effectiveResourceType, ct);
        return Ok(ApiResponse<PagedResult<AuditLogDto>>.Ok(result));
    }
}
