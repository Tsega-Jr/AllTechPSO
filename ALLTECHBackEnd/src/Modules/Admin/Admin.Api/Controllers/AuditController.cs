using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

// Admin's own audit trail (approvals, fees). Not on ApiRoutes.Audit: Identity owns
// api/v1/audit and the gateway routes it there; /api/v1/admin/* routes to Admin.Api.
[ApiController]
[Authorize]
[Route(ApiRoutes.Root + "/admin/audit")]
public class AuditController(IAuditService auditService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("audit.view")]
    public async Task<ActionResult<ApiResponse<PagedAuditLogs>>> List(
        [FromQuery] string? search,
        [FromQuery] string? module,
        [FromQuery] string? action,
        [FromQuery] string? actorId,
        [FromQuery] string? entityType,
        [FromQuery] string? entityId,
        [FromQuery] string? merchantId,
        [FromQuery] string? outcome,
        [FromQuery] string? correlationId,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var filter = new AuditLogFilter(search, module, action, actorId, entityType,
            entityId, merchantId, outcome, correlationId, from, to,
            page, Math.Clamp(pageSize, 1, 200));
        var result = await auditService.ListAsync(filter, ct);
        return Ok(ApiResponse<PagedAuditLogs>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("audit.view")]
    public async Task<ActionResult<ApiResponse<AuditLogDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await auditService.GetAsync(id, ct);
        return Ok(ApiResponse<AuditLogDto>.Ok(result));
    }
}
