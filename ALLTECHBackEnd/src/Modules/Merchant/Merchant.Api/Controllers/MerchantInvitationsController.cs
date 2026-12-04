using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Api.Controllers;

[AllowAnonymous]
[Route("api/v1/merchants/invitations")]
public class MerchantInvitationsController(IMerchantUserService merchantUserService) : BaseApiController
{
    /// <summary>
    /// Validates an invitation token for the accept-invite page and returns invitation context.
    /// </summary>
    [HttpGet("validate")]
    public async Task<ActionResult<ApiResponse<ValidateInvitationResponse>>> Validate(
        [FromQuery] string token,
        CancellationToken ct)
    {
        var result = await merchantUserService.ValidateInvitationAsync(token, ct);
        return Ok(ApiResponse<ValidateInvitationResponse>.Ok(result));
    }

    /// <summary>
    /// Accepts a merchant portal team invitation, sets password and contact details, and activates portal access.
    /// </summary>
    [HttpPost("accept")]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MerchantUserDto>>> Accept(
        [FromBody] AcceptMerchantInviteRequest request,
        CancellationToken ct)
    {
        var result = await merchantUserService.AcceptInvitationAsync(request, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserDto>.Ok(result));
    }
}
