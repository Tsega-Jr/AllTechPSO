using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Implementation.Services;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Api.Controllers;

[Authorize]
[Route("api/v1/merchants/me/users")]
public class MerchantUsersController(IMerchantUserService merchantUserService) : BaseApiController
{
    /// <summary>
    /// Returns effective permissions and role for the currently authenticated merchant team member.
    /// </summary>
    [HttpGet("my-permissions")]
    public async Task<ActionResult<ApiResponse<MyPermissionsDto>>> GetMyPermissions(CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.GetMyEffectivePermissionsAsync(actorUserId, ct);
        return Ok(ApiResponse<MyPermissionsDto>.Ok(result));
    }

    /// <summary>
    /// Lists all team members and pending invitations for the authenticated merchant, including last login times.
    /// </summary>
    [HttpGet]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantUserDto>>>> List(CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var users = await merchantUserService.ListUsersAsync(actorUserId, ct);
        return Ok(ApiResponse<IReadOnlyList<MerchantUserDto>>.Ok(users));
    }

    /// <summary>
    /// Invites a new user by email with an assigned role (owner, finance, developer, support).
    /// </summary>
    [HttpPost("invite")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> Invite(
        [FromBody] InviteMerchantUserRequest request,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var actorEmail = CurrentActor?.Email;
        var result = await merchantUserService.InviteUserAsync(actorUserId, actorEmail, RemoteIpAddress, request, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// Changes the role of an existing merchant team member.
    /// </summary>
    [HttpPatch("{id:guid}/role")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> ChangeRole(
        Guid id,
        [FromBody] ChangeMerchantUserRoleRequest request,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.ChangeRoleAsync(actorUserId, id, request, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// Gets encrypted effective permissions for a specific merchant team member.
    /// </summary>
    [HttpGet("{id:guid}/permissions")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<UserPermissionsDto>>> GetPermissions(
        Guid id,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.GetUserPermissionsAsync(actorUserId, id, ct);
        return Ok(ApiResponse<UserPermissionsDto>.Ok(result));
    }

    /// <summary>
    /// Customizes or updates permissions for an existing merchant team member.
    /// Accepts encrypted or plaintext permissions.
    /// </summary>
    [HttpPatch("{id:guid}/permissions")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> ChangePermissions(
        Guid id,
        [FromBody] ChangeMerchantUserPermissionsRequest request,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var perms = request.Permissions;
        var enc = request.EncryptedPermissions ?? request.Encrypted;
        if (!string.IsNullOrWhiteSpace(enc))
        {
            perms = MerchantPermissionsCipher.Decrypt(enc, actorUserId);
        }

        var result = await merchantUserService.ChangePermissionsAsync(actorUserId, id, perms ?? [], RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// Designates an active merchant team member as the Head of their department/role.
    /// </summary>
    [HttpPut("{id:guid}/set-head")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> SetHead(
        Guid id,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.SetDepartmentHeadAsync(actorUserId, id, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// Revokes an invitation or deactivates an active merchant user's access.
    /// </summary>
    [HttpPost("{id:guid}/revoke")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> Revoke(
        Guid id,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.RevokeUserAsync(actorUserId, id, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// Activates/reactivates a disabled merchant user.
    /// </summary>
    [HttpPost("{id:guid}/activate")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> Activate(
        Guid id,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.ActivateUserAsync(actorUserId, id, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }

    /// <summary>
    /// DELETE alias for revoking a user or invitation.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [RequiresPermission("merchant.users.manage")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> Delete(
        Guid id,
        CancellationToken ct)
    {
        var actorUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantUserService.RevokeUserAsync(actorUserId, id, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }
}
