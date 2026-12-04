using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;

namespace AllTech.Shared.Http;

[ApiController]
public abstract class BaseApiController : ControllerBase
{
    /// <summary>Resolves the authenticated caller, or null when the request is anonymous.</summary>
    protected Actor? CurrentActor
    {
        get
        {
            var idValue = User.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (idValue is null)
            {
                idValue = User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier);
            }

            var email = User.FindFirstValue(JwtRegisteredClaimNames.Email) ?? string.Empty;
            return Guid.TryParse(idValue, out var id) ? new Actor(id, email) : null;
        }
    }

    protected string? RemoteIpAddress => HttpContext.Connection.RemoteIpAddress?.ToString();
}