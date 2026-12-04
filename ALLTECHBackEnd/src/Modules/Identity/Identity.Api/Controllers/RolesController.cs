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
[Route(ApiRoutes.Roles)]
public class RolesController(IRoleService roleService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("roles.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RoleDto>>>> List(CancellationToken ct)
    {
        var result = await roleService.ListAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<RoleDto>>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("roles.view")]
    public async Task<ActionResult<ApiResponse<RoleDetailDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await roleService.GetAsync(id, ct);
        return Ok(ApiResponse<RoleDetailDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("roles.create")]
    public async Task<ActionResult<ApiResponse<RoleDetailDto>>> Create(CreateRoleRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await roleService.CreateAsync(actor, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<RoleDetailDto>.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("roles.edit")]
    public async Task<ActionResult<ApiResponse<RoleDetailDto>>> Update(Guid id, UpdateRoleRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await roleService.UpdateAsync(actor, id, request, ct);
        return Ok(ApiResponse<RoleDetailDto>.Ok(result));
    }

    [HttpPut("{id:guid}/permissions")]
    [RequiresPermission("roles.managePermissions")]
    public async Task<ActionResult<ApiResponse<RoleDetailDto>>> AssignPermissions(Guid id, AssignPermissionsRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await roleService.AssignPermissionsAsync(actor, id, request, ct);
        var result = await roleService.GetAsync(id, ct);
        return Ok(ApiResponse<RoleDetailDto>.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    [RequiresPermission("roles.delete")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await roleService.DeleteAsync(actor, id, ct);
        return NoContent();
    }
}