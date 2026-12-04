using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace AllTech.Payments.Implementation.Services.Encryption;

/// <summary>
/// AES-256-GCM implementation of <see cref="ICredentialEncryptionService"/>.
///
/// Stored format (base64-encoded bytes):
///   [ 12 bytes nonce | ciphertext bytes | 16 bytes authentication tag ]
///
/// The encryption key is loaded from:
///   appsettings.json → Encryption:CredentialKey (base64, exactly 32 bytes when decoded)
///
/// To generate a key:
///   [Convert]::ToBase64String((1..32 | % { Get-Random -Max 256 })) # PowerShell
/// </summary>
public sealed class AesCredentialEncryptionService : ICredentialEncryptionService
{
    private const int NonceSizeBytes = 12;  // 96-bit nonce — AES-GCM standard
    private const int TagSizeBytes   = 16;  // 128-bit authentication tag

    private readonly byte[] _key;

    public AesCredentialEncryptionService(IConfiguration configuration)
    {
        var keyBase64 = configuration["Encryption:CredentialKey"]
            ?? throw new InvalidOperationException(
                "Encryption:CredentialKey is not configured. " +
                "Add a 32-byte Base64 key to appsettings.json under Encryption:CredentialKey.");

        _key = Convert.FromBase64String(keyBase64);

        if (_key.Length != 32)
        {
            throw new InvalidOperationException(
                $"Encryption:CredentialKey must decode to exactly 32 bytes (AES-256). " +
                $"Got {_key.Length} bytes.");
        }
    }

    /// <inheritdoc/>
    public string Encrypt(string plaintext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(plaintext);

        var plaintextBytes = Encoding.UTF8.GetBytes(plaintext);
        var nonce          = new byte[NonceSizeBytes];
        var ciphertext     = new byte[plaintextBytes.Length];
        var tag            = new byte[TagSizeBytes];

        RandomNumberGenerator.Fill(nonce);

        using var aes = new AesGcm(_key, TagSizeBytes);
        aes.Encrypt(nonce, plaintextBytes, ciphertext, tag);

        // Layout: nonce | ciphertext | tag
        var combined = new byte[NonceSizeBytes + ciphertext.Length + TagSizeBytes];
        nonce.CopyTo(combined, 0);
        ciphertext.CopyTo(combined, NonceSizeBytes);
        tag.CopyTo(combined, NonceSizeBytes + ciphertext.Length);

        return Convert.ToBase64String(combined);
    }

    /// <inheritdoc/>
    public string Decrypt(string ciphertext)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ciphertext);

        var combined       = Convert.FromBase64String(ciphertext);
        var nonce          = combined[..NonceSizeBytes];
        var tag            = combined[^TagSizeBytes..];
        var encryptedBytes = combined[NonceSizeBytes..^TagSizeBytes];
        var plaintextBytes = new byte[encryptedBytes.Length];

        using var aes = new AesGcm(_key, TagSizeBytes);
        aes.Decrypt(nonce, encryptedBytes, tag, plaintextBytes);

        return Encoding.UTF8.GetString(plaintextBytes);
    }
}
