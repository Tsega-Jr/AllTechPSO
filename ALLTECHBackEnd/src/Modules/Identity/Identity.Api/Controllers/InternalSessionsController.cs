using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Identity.Api.Controllers;

/// <summary>
/// Service-to-service: other APIs ask whether a bearer token was ended by sign-out. Requires the
/// internal key; never reachable with a user token.
/// </summary>
[AllowAnonymous]
public class InternalSessionsController(
    IAuthService authService,
    Microsoft.Extensions.Configuration.IConfiguration configuration,
    Microsoft.Extensions.Hosting.IHostEnvironment environment) : BaseApiController
{
    public sealed record SessionStatus(bool Revoked);

    [HttpGet("/internal/v1/sessions/{jti}/revoked")]
    public async Task<IActionResult> IsRevoked(string jti, CancellationToken cancellationToken)
    {
        var rejected = InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);
        if (rejected is not null)
        {
            return rejected;
        }

        var revoked = await authService.IsSessionRevokedAsync(jti, cancellationToken);
        return Ok(ApiResponse<SessionStatus>.Ok(new SessionStatus(revoked)));
    }
}
