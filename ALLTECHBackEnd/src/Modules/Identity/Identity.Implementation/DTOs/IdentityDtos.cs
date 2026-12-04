using System.ComponentModel.DataAnnotations;
using AllTech.Identity.Infrastructure.Enums;

namespace AllTech.Identity.Implementation.DTOs;

public record UserDto(
    Guid Id,
    string Phone,
    string? Email,
    string FullName,
    UserType Type,
    UserStatus Status,
    DateTime CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTime? LastLoginAtUtc,
    bool MustChangePassword,
    IReadOnlyList<Guid> RoleIds,
    bool MfaEnabled = false);

public record UserDetailDto(
    Guid Id,
    string Phone,
    string? Email,
    string FullName,
    UserType Type,
    UserStatus Status,
    DateTime CreatedAtUtc,
    Guid? CreatedByUserId,
    DateTime? LastLoginAtUtc,
    string? LastLoginIp,
    bool MustChangePassword,
    IReadOnlyList<RoleDto> Roles,
    IReadOnlyList<string> Permissions,
    bool MfaEnabled = false);

public record CreateUserRequest(
    [param: Required, StringLength(32)] string Phone,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: Required, StringLength(200)] string FullName,
    UserType Type,
    UserStatus Status,
    [param: Required, StringLength(128)] string Password,
    IReadOnlyList<Guid>? RoleIds);

public record UpdateUserRequest(
    [param: Required, StringLength(32)] string Phone,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: Required, StringLength(200)] string FullName,
    UserType Type,
    UserStatus Status,
    IReadOnlyList<Guid>? RoleIds);

public record ResetPasswordRequest(
    [param: Required, StringLength(128)] string NewPassword);

public record AssignRolesRequest(IReadOnlyList<Guid> RoleIds);

public record RoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    int UserCount,
    IReadOnlyList<Guid> PermissionIds,
    string Scope = "platform",
    string Code = "");

public record RoleDetailDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem,
    int UserCount,
    IReadOnlyList<Guid> PermissionIds,
    IReadOnlyList<PermissionDto> Permissions,
    string Scope = "platform",
    string Code = "");

public record CreateRoleRequest(
    [param: Required, StringLength(100)] string Name,
    [param: StringLength(300)] string? Description,
    IReadOnlyList<Guid>? PermissionIds);

public record UpdateRoleRequest(
    [param: Required, StringLength(100)] string Name,
    [param: StringLength(300)] string? Description,
    IReadOnlyList<Guid>? PermissionIds);

public record AssignPermissionsRequest(IReadOnlyList<Guid> PermissionIds);

public record PermissionDto(Guid Id, string Code, string Module, string Description, bool IsSystem);

public record ChangePasswordRequest(
    [param: Required] string CurrentPassword,
    [param: Required] string NewPassword);

public record CreatePermissionRequest(
    [param: Required, StringLength(100)] string Code,
    [param: Required, StringLength(60)] string Module,
    [param: StringLength(300)] string? Description);

public record UpdatePermissionRequest(
    [param: Required, StringLength(100)] string Code,
    [param: Required, StringLength(60)] string Module,
    [param: StringLength(300)] string? Description);

public record EncryptedLoginRequest(
    [param: Required, StringLength(128)] string Username,
    [param: Required, StringLength(512)] string Password,
    [param: Required] long T,
    string? RequiredType = null);

public record LoginRequest(
    [param: Required, StringLength(32)] string Username,
    [param: Required, StringLength(128)] string Password,
    string? RequiredType = null);

public record ForgotPasswordRequest(
    [param: Required, StringLength(32)] string Phone,
    string? RequiredType = null,
    string? ClientBaseUrl = null);

public record PasswordResetRequest(
    [param: Required, StringLength(32)] string Phone,
    [param: Required, StringLength(256)] string Token,
    [param: Required, StringLength(128)] string NewPassword);

/// <param name="MfaSetupRequired">True when policy requires this account to enrol in MFA before using guarded endpoints.</param>
public record AuthResponse(string AccessToken, UserDto User, IReadOnlyList<string> Roles, IReadOnlyList<string> Permissions, bool MfaSetupRequired = false);

/// <summary>Either a session (no MFA) or a challenge for the second login step.</summary>
public record LoginResult(AuthResponse? Session, MfaChallengeDto? Mfa);

public record MfaChallengeDto(string MfaToken, int ExpiresInSeconds);

public record MfaVerifyRequest(
    [param: Required, StringLength(128)] string MfaToken,
    [param: Required, StringLength(32)] string Code);

public record MfaCodeRequest([param: Required, StringLength(32)] string Code);

public record MfaDisableRequest(
    [param: Required, StringLength(128)] string Password,
    [param: Required, StringLength(32)] string Code);

public record MfaStatusDto(bool Enabled, DateTime? EnabledAtUtc, int RecoveryCodesRemaining, bool Required);

/// <param name="SecretKey">Base32 key for manual entry, grouped in fours.</param>
public record MfaSetupDto(string SecretKey, string OtpAuthUri);

/// <summary>Shown once; only hashes are stored.</summary>
public record MfaRecoveryCodesDto(IReadOnlyList<string> RecoveryCodes);

public record RegisterMerchantUserRequest(
    [param: Required, StringLength(32)] string Phone,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: Required, StringLength(200)] string FullName,
    [param: Required, StringLength(128)] string Password,
    [param: StringLength(50)] string? Role = null);

public record UpdateMerchantRoleRequest(
    [param: Required, StringLength(50)] string Role);

public record MerchantUserRegisteredDto(
    Guid Id,
    string Phone,
    string? Email,
    string FullName,
    string Type,
    string Status,
    IReadOnlyList<string> Roles);

// Actor is shared across modules; defined in AllTech.Shared.Http.