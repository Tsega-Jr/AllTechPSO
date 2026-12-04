using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/maintenance-windows")]
public class MaintenanceWindowsController(IMaintenanceWindowService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MaintenanceWindowDto>>>> List(
        [FromQuery] bool? activeOnly,
        CancellationToken ct)
    {
        var result = await service.ListAsync(activeOnly, ct);
        return Ok(ApiResponse<IReadOnlyList<MaintenanceWindowDto>>.Ok(result));
    }

    // Any signed-in user (banner in the admin shell); no specific permission required.
    [HttpGet("active")]
    public async Task<ActionResult<ApiResponse<MaintenanceWindowDto?>>> Active(CancellationToken ct)
    {
        var result = await service.GetActiveAsync(ct);
        return Ok(ApiResponse<MaintenanceWindowDto?>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<MaintenanceWindowDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await service.GetAsync(id, ct);
        return Ok(ApiResponse<MaintenanceWindowDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<MaintenanceWindowDto>>> Create(
        [FromBody] CreateMaintenanceWindowRequest request,
        CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await service.CreateAsync(actor.UserId, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<MaintenanceWindowDto>.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<MaintenanceWindowDto>>> Update(
        Guid id,
        [FromBody] UpdateMaintenanceWindowRequest request,
        CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await service.UpdateAsync(id, actor.UserId, request, ct);
        return Ok(ApiResponse<MaintenanceWindowDto>.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        await service.DeleteAsync(id, ct);
        return NoContent();
    }
}
