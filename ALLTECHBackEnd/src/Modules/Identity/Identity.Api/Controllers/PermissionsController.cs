using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Authorization;
using AllTech.Shared.Routing;
using AllTech.Shared.Http;
using AllTech.Shared.ApiResponse;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;

namespace AllTech.Identity.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.Permissions)]
public class PermissionsController(IPermissionService permissionService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("permissions.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PermissionDto>>>> List(CancellationToken ct)
    {
        var result = await permissionService.ListAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<PermissionDto>>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("permissions.create")]
    public async Task<ActionResult<ApiResponse<PermissionDto>>> Create(CreatePermissionRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await permissionService.CreateAsync(actor, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<PermissionDto>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("permissions.view")]
    public async Task<ActionResult<ApiResponse<PermissionDto>>> Get(Guid id, CancellationToken ct)
    {
        var permission = (await permissionService.ListAsync(ct)).FirstOrDefault(p => p.Id == id);
        if (permission is null)
        {
            return NotFound(ApiResponse<object>.Fail("permission.not_found", $"Permission '{id}' was not found."));
        }

        return Ok(ApiResponse<PermissionDto>.Ok(permission));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("permissions.edit")]
    public async Task<ActionResult<ApiResponse<PermissionDto>>> Update(Guid id, UpdatePermissionRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await permissionService.UpdateAsync(actor, id, request, ct);
        return Ok(ApiResponse<PermissionDto>.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    [RequiresPermission("permissions.delete")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await permissionService.DeleteAsync(actor, id, ct);
        return NoContent();
    }
}