using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Services;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Identity.Api.Controllers;

/// <summary>
/// The signed-in user's own two-factor settings. Deliberately not permission-guarded, so an
/// account that policy requires to enrol can still reach these endpoints.
/// </summary>
[ApiController]
[Authorize]
[Route(ApiRoutes.Auth + "/mfa")]
public class MfaController(IMfaService mfa) : BaseApiController
{
    [HttpGet]
    public async Task<ActionResult<ApiResponse<MfaStatusDto>>> Status(CancellationToken ct)
        => Ok(ApiResponse<MfaStatusDto>.Ok(await mfa.GetStatusAsync(CurrentActor!, ct)));

    [HttpPost("setup")]
    public async Task<ActionResult<ApiResponse<MfaSetupDto>>> Setup(CancellationToken ct)
        => Ok(ApiResponse<MfaSetupDto>.Ok(await mfa.BeginSetupAsync(CurrentActor!, ct)));

    [HttpPost("enable")]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MfaRecoveryCodesDto>>> Enable(MfaCodeRequest request, CancellationToken ct)
        => Ok(ApiResponse<MfaRecoveryCodesDto>.Ok(await mfa.EnableAsync(CurrentActor!, request, ct)));

    [HttpPost("disable")]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<object>>> Disable(MfaDisableRequest request, CancellationToken ct)
    {
        await mfa.DisableAsync(CurrentActor!, request, ct);
        return Ok(ApiResponse<object>.Ok(new { message = "Two-factor authentication is off." }));
    }

    [HttpPost("recovery-codes")]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MfaRecoveryCodesDto>>> RegenerateRecoveryCodes(MfaCodeRequest request, CancellationToken ct)
        => Ok(ApiResponse<MfaRecoveryCodesDto>.Ok(await mfa.RegenerateRecoveryCodesAsync(CurrentActor!, request, ct)));
}
