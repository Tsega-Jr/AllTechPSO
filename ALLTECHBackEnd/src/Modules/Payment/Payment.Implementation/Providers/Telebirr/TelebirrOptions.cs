namespace AllTech.Payments.Implementation.Providers.Telebirr;

/// <summary>
/// Telebirr (PAY-03-T01) provider configuration. Bound from the "Telebirr"
/// configuration section. Credentials must come from configuration / secret
/// storage — never from API requests, never hardcoded.
/// </summary>
public class TelebirrOptions
{
    /// <summary>Telebirr-issued application id (appId).</summary>
    public string AppId { get; set; } = string.Empty;

    /// <summary>Telebirr-issued merchant short code.</summary>
    public string ShortCode { get; set; } = string.Empty;

    /// <summary>
    /// AllTech's private key (PKCS#1 or PKCS#8 PEM) used to RSA-sign outbound
    /// requests (SHA256withRSA). Leave empty until provisioned — the adapter
    /// then reports an honest "not configured" failure instead of sending
    /// unsigned traffic.
    /// </summary>
    public string PrivateKeyPem { get; set; } = string.Empty;

    /// <summary>
    /// Telebirr's public key (PEM) used to verify inbound callback
    /// signatures. Empty means callbacks cannot be verified yet.
    /// </summary>
    public string PublicKeyPem { get; set; } = string.Empty;

    /// <summary>Relative path for payment creation on the Telebirr gateway.</summary>
    public string CreatePath { get; set; } = "api/toPay";

    /// <summary>
    /// Relative path for order status inquiry. Must be confirmed against the
    /// live/sandbox API before production use (endpoint name is provisional).
    /// </summary>
    public string QueryPath { get; set; } = "api/queryOrder";

    /// <summary>True when every value required for signing is present.</summary>
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(AppId) &&
        !string.IsNullOrWhiteSpace(PrivateKeyPem);
}
