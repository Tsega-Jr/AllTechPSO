using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.OperationalAlerts)]
public class OperationalAlertsController(IOperationalAlertService alertService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("operational_alerts.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<OperationalAlertDto>>>> List(
        [FromQuery] string? status,
        [FromQuery] string? severity,
        CancellationToken ct)
    {
        var result = await alertService.ListAsync(status, severity, ct);
        return Ok(ApiResponse<IReadOnlyList<OperationalAlertDto>>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("operational_alerts.manage")]
    public async Task<ActionResult<ApiResponse<OperationalAlertDto>>> Create(CreateAlertRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await alertService.CreateAsync(actor.UserId, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<OperationalAlertDto>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("operational_alerts.view")]
    public async Task<ActionResult<ApiResponse<OperationalAlertDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await alertService.GetAsync(id, ct);
        return Ok(ApiResponse<OperationalAlertDto>.Ok(result));
    }

    [HttpPost("{id:guid}/acknowledge")]
    [RequiresPermission("operational_alerts.manage")]
    public async Task<ActionResult<ApiResponse<OperationalAlertDto>>> Acknowledge(Guid id, AcknowledgeAlertRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await alertService.AcknowledgeAsync(actor.UserId, id, request, ct);
        return Ok(ApiResponse<OperationalAlertDto>.Ok(result));
    }

    [HttpPost("{id:guid}/resolve")]
    [RequiresPermission("operational_alerts.manage")]
    public async Task<ActionResult<ApiResponse<OperationalAlertDto>>> Resolve(Guid id, ResolveAlertRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await alertService.ResolveAsync(actor.UserId, id, request, ct);
        return Ok(ApiResponse<OperationalAlertDto>.Ok(result));
    }
}
