using System.Security.Cryptography;
using System.Text;

namespace AllTech.Payments.Implementation.Providers.Telebirr;

/// <summary>
/// Telebirr request signer (PAY-03-T01): canonical string of the non-empty
/// request parameters sorted by key, SHA-256 hashed, then RSA-signed
/// (PKCS#1 v1.5, SHA256withRSA) with AllTech's private key and Base64-encoded.
/// Callback signatures are verified against Telebirr's public key with the
/// same canonicalization.
/// <para>
/// NOTE (spec risk): the exact signed field set must be validated against the
/// Telebirr sandbox once credentials are provisioned; the algorithm here
/// follows the documented RSA/SHA-256 pattern and is field-agnostic by design.
/// </para>
/// </summary>
public class TelebirrRsaSigner
{
    private readonly RSA? _privateKey;
    private readonly RSA? _publicKey;

    public TelebirrRsaSigner(TelebirrOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.PrivateKeyPem))
        {
            _privateKey = RSA.Create();
            _privateKey.ImportFromPem(options.PrivateKeyPem);
        }

        if (!string.IsNullOrWhiteSpace(options.PublicKeyPem))
        {
            _publicKey = RSA.Create();
            _publicKey.ImportFromPem(options.PublicKeyPem);
        }
    }

    public TelebirrRsaSigner(string privateKeyPem, string publicKeyPem)
        : this(new TelebirrOptions { PrivateKeyPem = privateKeyPem, PublicKeyPem = publicKeyPem })
    {
    }

    public bool CanSign => _privateKey != null;

    public bool CanVerify => _publicKey != null;

    /// <summary>
    /// Canonical parameter string: non-empty values only, keys sorted
    /// ordinally, joined as <c>k=v</c> with <c>&amp;</c>. Deterministic by
    /// construction — the property duplicate-callback and retry safety relies on.
    /// </summary>
    public static string Canonicalize(IReadOnlyDictionary<string, string> parameters)
    {
        return string.Join("&", parameters
            .Where(kv => !string.IsNullOrWhiteSpace(kv.Value))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal)
            .Select(kv => $"{kv.Key}={kv.Value}"));
    }

    /// <summary>Signs the canonical string; returns null when no private key is configured.</summary>
    public string? Sign(IReadOnlyDictionary<string, string> parameters)
    {
        if (_privateKey is null) return null;

        var canonical = Canonicalize(parameters);
        var signature = _privateKey.SignData(
            Encoding.UTF8.GetBytes(canonical),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);

        return Convert.ToBase64String(signature);
    }

    /// <summary>Verifies a signature over the canonical string; false when unverifiable.</summary>
    public bool Verify(IReadOnlyDictionary<string, string> parameters, string? signature)
    {
        if (_publicKey is null || string.IsNullOrWhiteSpace(signature)) return false;

        var canonical = Canonicalize(parameters);
        return _publicKey.VerifyData(
            Encoding.UTF8.GetBytes(canonical),
            Convert.FromBase64String(signature),
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
    }
}
