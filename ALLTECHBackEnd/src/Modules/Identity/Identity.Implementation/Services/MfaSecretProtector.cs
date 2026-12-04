using System.Security.Cryptography;
using System.Text;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// Encrypts TOTP secrets at rest with AES-256-GCM. A database dump alone does not reveal the
/// secrets; the key lives in configuration (Security:Mfa:EncryptionKey), not in the database.
/// Stored form: "v1:" + base64(nonce[12] | ciphertext | tag[16]).
/// </summary>
public sealed class MfaSecretProtector
{
    private const string Prefix = "v1:";
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private readonly byte[] _key;

    public MfaSecretProtector(byte[] key)
    {
        if (key.Length != 32)
        {
            throw new ArgumentException("The MFA encryption key must be 32 bytes.", nameof(key));
        }
        _key = key;
    }

    /// <summary>Derives a key from another secret (used outside Production when no dedicated key is configured).</summary>
    public static byte[] DeriveKey(string secret)
        => HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secret), 32,
            info: Encoding.ASCII.GetBytes("AllTech-mfa-secret-v1"));

    public string Protect(byte[] secret)
    {
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[secret.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(_key, TagSize))
        {
            aes.Encrypt(nonce, secret, cipher, tag, Encoding.ASCII.GetBytes(Prefix));
        }
        return Prefix + Convert.ToBase64String([.. nonce, .. cipher, .. tag]);
    }

    public byte[] Unprotect(string stored)
    {
        if (!stored.StartsWith(Prefix, StringComparison.Ordinal))
        {
            throw new CryptographicException("Unknown MFA secret format.");
        }
        var blob = Convert.FromBase64String(stored[Prefix.Length..]);
        if (blob.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("MFA secret is truncated.");
        }
        var nonce = blob.AsSpan(0, NonceSize);
        var tag = blob.AsSpan(blob.Length - TagSize);
        var cipher = blob.AsSpan(NonceSize, blob.Length - NonceSize - TagSize);
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, cipher, tag, plain, Encoding.ASCII.GetBytes(Prefix));
        return plain;
    }
}
