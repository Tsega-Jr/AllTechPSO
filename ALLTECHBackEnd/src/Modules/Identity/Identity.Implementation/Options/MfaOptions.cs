namespace AllTech.Identity.Implementation.Options;

/// <summary>Bound from "Security:Mfa".</summary>
public sealed class MfaOptions
{
    public const string SectionName = "Security:Mfa";

    /// <summary>
    /// Base64 of 32 random bytes, used to encrypt TOTP secrets at rest (AES-256-GCM).
    /// Required in Production (Security__Mfa__EncryptionKey). Elsewhere, when unset, a key is
    /// derived from Jwt:TokenSecret, so rotating that secret would invalidate enrolled authenticators.
    /// </summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Name shown in the authenticator app.</summary>
    public string Issuer { get; set; } = "AllTech";

    /// <summary>How long the second login step stays open after a correct password.</summary>
    public int ChallengeMinutes { get; set; } = 5;

    /// <summary>Wrong codes allowed per login challenge before the password must be entered again.</summary>
    public int MaxChallengeFailures { get; set; } = 5;

    /// <summary>
    /// When true, staff accounts without MFA get a token that every permission-guarded endpoint
    /// refuses until they enrol (they can still reach their profile and the MFA setup endpoints).
    /// </summary>
    public bool RequiredForStaff { get; set; }
}
