using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;

namespace AllTech.Identity.Implementation.Interfaces;

public interface IAuthService
{
    /// <summary>Returns a session, or an MFA challenge when the account has two-factor authentication on.</summary>
    Task<LoginResult> LoginAsync(LoginRequest request, string? ipAddress, CancellationToken ct = default);

    /// <summary>Second login step: exchanges the challenge token and an authenticator or recovery code for a session.</summary>
    Task<AuthResponse> VerifyMfaAsync(MfaVerifyRequest request, string? ipAddress, CancellationToken ct = default);
    Task<AuthResponse> GetCurrentUserAsync(Actor actor, CancellationToken ct = default);
    Task ForgotPasswordAsync(ForgotPasswordRequest request, string? ipAddress, CancellationToken ct = default);

    Task ResetPasswordAsync(PasswordResetRequest request, CancellationToken ct = default);

    Task ChangePasswordAsync(Actor actor, ChangePasswordRequest request, CancellationToken ct = default);

    Task LogoutAsync(Actor actor, string? ipAddress, CancellationToken ct = default);

    /// <summary>Ends one access token server-side, until it would have expired anyway.</summary>
    Task RevokeSessionAsync(string jti, Guid? userId, DateTime expiresAtUtc, CancellationToken ct = default);

    /// <summary>True when an access token was ended by sign-out and has not yet expired.</summary>
    Task<bool> IsSessionRevokedAsync(string jti, CancellationToken ct = default);

    Task<MerchantUserRegisteredDto> RegisterMerchantUserAsync(RegisterMerchantUserRequest request, string? ipAddress, CancellationToken ct = default);

    Task UpdateMerchantUserRoleAsync(Guid userId, string roleCodeOrName, CancellationToken ct = default);
}