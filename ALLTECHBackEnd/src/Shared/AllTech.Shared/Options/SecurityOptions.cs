namespace AllTech.Shared.Options;

/// <summary>
/// Login-throttling, password-reset and origin/host validation settings.
/// Secret values never live here; they come from environment configuration.
/// </summary>
public class SecurityOptions
{
    public int MaxLoginAttempts { get; set; } = 5;
    public int LockoutMinutes { get; set; } = 15;
    public int ResetTokenTtlMinutes { get; set; } = 30;

    /// <summary>Canonical public base URL used to build password-reset links.</summary>
    public string PublicBaseUrl { get; set; } = "http://localhost:7071";

    /// <summary>Canonical public base URL used to build password-reset links for merchant portal.</summary>
    public string? MerchantPublicBaseUrl { get; set; } = "http://localhost:7073";

    public bool EnforceOriginValidation { get; set; } = true;

    /// <summary>Populated at startup from Cors:AllowedOrigins.</summary>
    public string[] AllowedOrigins { get; set; } = [];

    /// <summary>Populated at startup from the top-level AllowedHosts setting.</summary>
    public string[] AllowedHosts { get; set; } = [];
}