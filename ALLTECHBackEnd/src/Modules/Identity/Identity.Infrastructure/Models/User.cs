using AllTech.Identity.Infrastructure.Enums;

namespace AllTech.Identity.Infrastructure.Models;

public class User : BaseEntity
{
    /// <summary>The login username: the primary, required identifier.</summary>
    public string Phone { get; set; } = string.Empty;

    /// <summary>Optional secondary contact; unique only when present.</summary>
    public string? Email { get; set; }

    public string FullName { get; set; } = string.Empty;
    public UserType Type { get; set; } = UserType.Staff;
    public UserStatus Status { get; set; } = UserStatus.Pending;
    public string PasswordHash { get; set; } = string.Empty;
    public bool MustChangePassword { get; set; }
    public int FailedLoginAttempts { get; set; }
    public DateTime? LockedUntilUtc { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
    public string? LastLoginIp { get; set; }
    public string? PasswordResetTokenHash { get; set; }
    public DateTime? PasswordResetExpiresAtUtc { get; set; }
    public Guid? CreatedByUserId { get; set; }

    // --- Multi-factor authentication (TOTP) ---
    public bool MfaEnabled { get; set; }
    public DateTime? MfaEnabledAtUtc { get; set; }
    /// <summary>The authenticator secret, encrypted (MfaSecretProtector). Never stored in clear.</summary>
    public string? MfaSecretProtected { get; set; }
    /// <summary>Secret issued by setup but not yet confirmed with a code.</summary>
    public string? MfaPendingSecretProtected { get; set; }
    /// <summary>Last accepted TOTP time step; codes at or before it are rejected (no replay).</summary>
    public long? MfaLastUsedStep { get; set; }
    /// <summary>SHA-256 hashes of unused single-use recovery codes, ';'-separated.</summary>
    public string? MfaRecoveryCodeHashes { get; set; }
    /// <summary>Hash of the one-time token for the second login step.</summary>
    public string? MfaChallengeHash { get; set; }
    public DateTime? MfaChallengeExpiresAtUtc { get; set; }
    public int MfaChallengeFailures { get; set; }
    public List<UserRole> UserRoles { get; set; } = [];
}