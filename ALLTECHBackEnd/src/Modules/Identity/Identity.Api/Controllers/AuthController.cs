using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Exceptions;
using AllTech.Identity.Implementation.DTOs;
using AllTech.Identity.Implementation.Interfaces;

namespace AllTech.Identity.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.Auth)]
public class AuthController(IAuthService authService) : BaseApiController
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<object>> Login(EncryptedLoginRequest request, CancellationToken ct)
    {
        var username = DecodeBase64(request.Username);
        var password = DecodeBase64(request.Password);
        EnsureTimestampFresh(request.T);

        var result = await authService.LoginAsync(new LoginRequest(username, password, request.RequiredType), RemoteIpAddress, ct);

        if (result.Mfa is { } challenge)
        {
            // Same envelope, no token yet: the client must call mfa/verify with this challenge.
            return Ok(new
            {
                success = true,
                message = "Enter the code from your authenticator app.",
                data = (string?)null,
                mfaRequired = true,
                mfaToken = challenge.MfaToken,
                expiresInSeconds = challenge.ExpiresInSeconds
            });
        }

        return Ok(new { success = true, message = "Logged in successfully", data = result.Session!.AccessToken });
    }

    /// <summary>Second login step for accounts with two-factor authentication.</summary>
    [HttpPost("mfa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<object>> VerifyMfa(MfaVerifyRequest request, CancellationToken ct)
    {
        var result = await authService.VerifyMfaAsync(request, RemoteIpAddress, ct);
        return Ok(new { success = true, message = "Logged in successfully", data = result.AccessToken });
    }

    [HttpPost("register-merchant")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MerchantUserRegisteredDto>>> RegisterMerchant(
        [FromBody] RegisterMerchantUserRequest request,
        CancellationToken ct)
    {
        var password = DecodeBase64OrPlain(request.Password);
        var req = request with { Password = password };
        var result = await authService.RegisterMerchantUserAsync(req, RemoteIpAddress, ct);
        return Ok(ApiResponse<MerchantUserRegisteredDto>.Ok(result));
    }

    [HttpPut("merchant-user/{userId:guid}/role")]
    [AllowAnonymous]
    public async Task<ActionResult<ApiResponse<object>>> UpdateMerchantRole(
        Guid userId,
        [FromBody] UpdateMerchantRoleRequest request,
        CancellationToken ct)
    {
        await authService.UpdateMerchantUserRoleAsync(userId, request.Role, ct);
        return Ok(ApiResponse<object>.Ok(new { success = true }));
    }

    private static string DecodeBase64OrPlain(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value;
        try
        {
            var bytes = Convert.FromBase64String(value.Trim());
            var decoded = Encoding.UTF8.GetString(bytes);
            if (!string.IsNullOrWhiteSpace(decoded) && decoded.All(c => !char.IsControl(c)))
            {
                return decoded;
            }
        }
        catch
        {
            // Non-base64 fallback
        }
        return value;
    }

    private static string DecodeBase64(string value)
    {
        try
        {
            return Encoding.UTF8.GetString(Convert.FromBase64String(value));
        }
        catch (FormatException)
        {
            throw new DomainException(400, "auth.bad_encoding", "The username and password must be Base64 encoded.");
        }
    }

    private static void EnsureTimestampFresh(long clientT)
    {
        if (Math.Abs(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - clientT) > TimeSpan.FromMinutes(10).TotalMilliseconds)
        {
            throw new DomainException(400, "auth.clock_skew", "The request timestamp is out of range.");
        }
    }

    [HttpGet("me")]
    public async Task<ActionResult<ApiResponse<AuthResponse>>> Me(CancellationToken ct)
    {
        var result = await authService.GetCurrentUserAsync(CurrentActor!, ct);
        return Ok(ApiResponse<AuthResponse>.Ok(result));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Logout(CancellationToken ct)
    {
        if (CurrentActor is null)
        {
            throw new DomainException(401, "auth.unauthorized", "You must be authenticated to log out.");
        }

        await authService.LogoutAsync(CurrentActor, RemoteIpAddress, ct);

        // End this access token on the server too: client-side deletion alone leaves it replayable.
        var jti = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Jti)?.Value;
        var expClaim = User.FindFirst(System.IdentityModel.Tokens.Jwt.JwtRegisteredClaimNames.Exp)?.Value;
        var expiresAt = long.TryParse(expClaim, out var expUnix)
            ? DateTimeOffset.FromUnixTimeSeconds(expUnix).UtcDateTime
            : DateTime.UtcNow.AddHours(24);
        await authService.RevokeSessionAsync(jti ?? string.Empty, CurrentActor.UserId, expiresAt, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Logged out successfully.")));
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await authService.ForgotPasswordAsync(request, RemoteIpAddress, ct);
        // Generic on purpose: never discloses whether the phone number exists.
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("If an account matches the phone number provided, password-reset instructions will be sent to its registered email address.")));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> ResetPassword(PasswordResetRequest request, CancellationToken ct)
    {
        await authService.ResetPasswordAsync(request, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Your password has been reset. You can now log in.")));
    }

    [HttpPost("change-password")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await authService.ChangePasswordAsync(CurrentActor!, request, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Your password has been updated.")));
    }
}