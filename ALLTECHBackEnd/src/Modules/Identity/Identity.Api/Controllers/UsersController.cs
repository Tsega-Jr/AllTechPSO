using System.ComponentModel.DataAnnotations;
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
[Route(ApiRoutes.Users)]
public class UsersController(IUserService userService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("users.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<UserDto>>>> List(
        [FromQuery][Range(1, int.MaxValue)] int page = 1,
        [FromQuery][Range(1, 100)] int pageSize = 20,
        [FromQuery][StringLength(100)] string? search = null,
        [FromQuery] Guid? roleId = null,
        [FromQuery][StringLength(32)] string? type = null,
        [FromQuery][StringLength(32)] string? status = null,
        [FromQuery][StringLength(32)] string? excludeType = null,
        CancellationToken ct = default)
    {
        var result = await userService.ListAsync(page, pageSize, search, roleId, type, status, excludeType, ct);
        return Ok(ApiResponse<PagedResult<UserDto>>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("users.view")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await userService.GetAsync(id, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("users.create")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> Create(CreateUserRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await userService.CreateAsync(actor, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<UserDetailDto>.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("users.edit")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> Update(Guid id, UpdateUserRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await userService.UpdateAsync(actor, id, request, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    [HttpPut("{id:guid}/roles")]
    [RequiresPermission("users.manageRoles")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> AssignRoles(Guid id, AssignRolesRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await userService.AssignRolesAsync(actor, id, request, ct);
        var result = await userService.GetAsync(id, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    [HttpPost("{id:guid}/password")]
    [RequiresPermission("users.resetPassword")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> ResetPassword(Guid id, ResetPasswordRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await userService.ResetPasswordAsync(actor, id, request, ct);
        var result = await userService.GetAsync(id, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    /// <summary>Clears a user's two-factor authentication (lost phone). They set it up again on next login.</summary>
    [HttpPost("{id:guid}/mfa/reset")]
    [RequiresPermission("users.resetPassword")]
    public async Task<ActionResult<ApiResponse<UserDetailDto>>> ResetMfa(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await userService.ResetMfaAsync(actor, id, ct);
        var result = await userService.GetAsync(id, ct);
        return Ok(ApiResponse<UserDetailDto>.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    [RequiresPermission("users.delete")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await userService.DeleteAsync(actor, id, ct);
        return NoContent();
    }
}