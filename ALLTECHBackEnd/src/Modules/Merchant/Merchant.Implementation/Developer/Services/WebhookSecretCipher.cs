using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Infrastructure.DataContexts;

namespace AllTech.Merchants.Implementation.Developer.Services;

/// <summary>
/// Encrypts merchant secrets that AllTech must be able to read back (webhook signing secrets, API
/// secret keys). The master key comes from configuration (Merchant:SecretEncryptionKey, base64 of
/// 32 random bytes) and is required in Production; each kind of secret uses its own subkey.
/// <para>
/// Previously each kind was encrypted with a key derived from a string constant in this repository,
/// so anyone with the source and a database copy could read every merchant's secrets. Those
/// "legacy" values stay readable and are re-encrypted at startup by
/// <see cref="MerchantSecretReencryption"/>; once every environment has run it, the legacy keys can go.
/// </para>
/// Format: "v2:" + base64(nonce[12] | ciphertext | tag[16]), AES-256-GCM.
/// </summary>
public abstract class MerchantSecretCipher
{
    public const string ConfigKey = "Merchant:SecretEncryptionKey";
    private const string Prefix = "v2:";
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;
    private readonly byte[] _legacyKey;

    protected MerchantSecretCipher(byte[] masterKey, string purpose, string legacyKeyMaterial)
    {
        if (masterKey.Length != 32)
        {
            throw new ArgumentException("The merchant secret encryption key must be 32 bytes.", nameof(masterKey));
        }
        _key = HKDF.DeriveKey(HashAlgorithmName.SHA256, masterKey, 32, info: Encoding.ASCII.GetBytes($"AllTech-merchant-{purpose}-v2"));
        _legacyKey = SHA256.HashData(Encoding.UTF8.GetBytes(legacyKeyMaterial));
    }

    /// <summary>
    /// Production requires the configured key. Elsewhere, when it is missing, it is derived from
    /// Jwt:TokenSecret (a per-deployment secret) with a warning, so development keeps working.
    /// </summary>
    public static byte[] ResolveMasterKey(IConfiguration configuration, IHostEnvironment environment, ILogger logger)
    {
        var configured = configuration[ConfigKey];
        if (!string.IsNullOrWhiteSpace(configured))
        {
            byte[] key;
            try { key = Convert.FromBase64String(configured); } catch (FormatException) { key = []; }
            return key.Length == 32
                ? key
                : throw new InvalidOperationException($"{ConfigKey} must be base64 of exactly 32 random bytes.");
        }

        if (environment.IsProduction())
        {
            throw new InvalidOperationException(
                $"{ConfigKey} (base64, 32 bytes) is required in Production to encrypt merchant webhook secrets and API keys.");
        }

        var jwtSecret = configuration["Jwt:TokenSecret"];
        if (string.IsNullOrWhiteSpace(jwtSecret))
        {
            throw new InvalidOperationException($"Set {ConfigKey} (or Jwt:TokenSecret) to encrypt merchant secrets.");
        }

        logger.LogWarning("{ConfigKey} is not set; deriving the merchant secret key from Jwt:TokenSecret. Set a dedicated key before production.", ConfigKey);
        return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(jwtSecret), 32,
            info: Encoding.ASCII.GetBytes("AllTech-merchant-master-v2"));
    }

    public string Encrypt(string plainSecret)
    {
        var plain = Encoding.UTF8.GetBytes(plainSecret);
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plain.Length];
        var tag = new byte[TagSize];
        using (var aes = new AesGcm(_key, TagSize))
        {
            aes.Encrypt(nonce, plain, cipher, tag);
        }
        return Prefix + Convert.ToBase64String([.. nonce, .. cipher, .. tag]);
    }

    /// <summary>Returns null when the value can't be decrypted (wrong key, corrupted, not a secret).</summary>
    public string? Decrypt(string stored)
    {
        try
        {
            return IsLegacy(stored) ? DecryptLegacy(stored) : DecryptV2(stored);
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or ArgumentException)
        {
            return null;
        }
    }

    public static bool IsLegacy(string stored) => !stored.StartsWith(Prefix, StringComparison.Ordinal);

    private string DecryptV2(string stored)
    {
        var blob = Convert.FromBase64String(stored[Prefix.Length..]);
        if (blob.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Truncated secret.");
        }
        var plain = new byte[blob.Length - NonceSize - TagSize];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(blob.AsSpan(0, NonceSize), blob.AsSpan(NonceSize, plain.Length), blob.AsSpan(blob.Length - TagSize), plain);
        return Encoding.UTF8.GetString(plain);
    }

    /// <summary>The previous format: AES-CBC, IV prepended, key derived from a source constant.</summary>
    private string DecryptLegacy(string stored)
    {
        var fullCipher = Convert.FromBase64String(stored);
        using var aes = Aes.Create();
        aes.Key = _legacyKey;
        var iv = new byte[aes.BlockSize / 8];
        var cipherBytes = new byte[fullCipher.Length - iv.Length];
        Buffer.BlockCopy(fullCipher, 0, iv, 0, iv.Length);
        Buffer.BlockCopy(fullCipher, iv.Length, cipherBytes, 0, cipherBytes.Length);
        using var decryptor = aes.CreateDecryptor(aes.Key, iv);
        return Encoding.UTF8.GetString(decryptor.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length));
    }

    /// <summary>The legacy encryption, only so tests can produce rows exactly as the old code wrote them.</summary>
    public string EncryptLegacyForTests(string plainSecret)
    {
        using var aes = Aes.Create();
        aes.Key = _legacyKey;
        aes.GenerateIV();
        using var encryptor = aes.CreateEncryptor(aes.Key, aes.IV);
        var plainBytes = Encoding.UTF8.GetBytes(plainSecret);
        return Convert.ToBase64String([.. aes.IV, .. encryptor.TransformFinalBlock(plainBytes, 0, plainBytes.Length)]);
    }
}

/// <summary>Merchant webhook endpoint signing secrets (stored as "{hash}|{encrypted}").</summary>
public sealed class WebhookSecretCipher(byte[] masterKey)
    : MerchantSecretCipher(masterKey, "webhook-secret", "AllTech-Merchant-WebhookSecret-Aes256-Key-Salt-2026");

/// <summary>
/// Reads API secret keys stored by older code ("{publicKey}|{encrypted}|{label}") so the startup job can
/// replace each with its last-four hint. New keys are never encrypted: only their hash is kept.
/// </summary>
public sealed class ApiKeySecretCipher(byte[] masterKey)
    : MerchantSecretCipher(masterKey, "api-secret-key", "AllTech-Merchant-SecretKey-Aes256-Key-Salt-2026");

/// <summary>
/// Once at startup: re-encrypts every merchant secret still in the legacy format with the
/// configured key. Safe to run repeatedly; never blocks startup.
/// </summary>
public sealed class MerchantSecretReencryption(
    IServiceScopeFactory scopes,
    WebhookSecretCipher webhookCipher,
    ApiKeySecretCipher apiKeyCipher,
    ILogger<MerchantSecretReencryption> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            var (webhooks, apiKeys) = await RunAsync(cancellationToken);
            if (webhooks + apiKeys > 0)
            {
                logger.LogInformation("Re-encrypted {Webhooks} webhook secret(s); removed {ApiKeys} stored API secret key(s), keeping only their hashes.", webhooks, apiKeys);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Merchant secret re-encryption skipped (database not reachable?); it runs again at next start.");
        }
    }

    public async Task<(int Webhooks, int ApiKeys)> RunAsync(CancellationToken cancellationToken = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MerchantDbContext>();

        var webhooks = 0;
        foreach (var endpoint in await db.WebhookEndpoints.Where(e => e.SecretHash.Contains("|")).ToListAsync(cancellationToken))
        {
            var parts = endpoint.SecretHash.Split('|');
            if (TryReencrypt(webhookCipher, parts, 1, "webhook endpoint", endpoint.Id))
            {
                endpoint.SecretHash = string.Join('|', parts);
                webhooks++;
            }
        }

        // API secret keys are no longer kept at all (only their hash, in KeyHash). Any secret still
        // stored from before is replaced by its last-four hint, then gone for good.
        var apiKeys = 0;
        foreach (var key in await db.ApiKeys.Where(k => k.KeyLabel.Contains("|")).ToListAsync(cancellationToken))
        {
            var parts = key.KeyLabel.Split('|');
            if (parts.Length < 2 || parts[1].Length == 0 || parts[1].StartsWith(ApiKeyService.HintPrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var plain = apiKeyCipher.Decrypt(parts[1]);
            parts[1] = plain is { Length: >= 4 } ? ApiKeyService.StoredHint(plain) : string.Empty;
            key.KeyLabel = string.Join('|', parts);
            apiKeys++;
        }

        if (webhooks + apiKeys > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        return (webhooks, apiKeys);
    }

    private bool TryReencrypt(MerchantSecretCipher cipher, string[] parts, int index, string what, Guid id)
    {
        if (parts.Length <= index || !MerchantSecretCipher.IsLegacy(parts[index]))
        {
            return false;
        }

        var plain = cipher.Decrypt(parts[index]);
        if (plain is null)
        {
            logger.LogWarning("{What} {Id} has a secret that can't be decrypted; it should be rotated.", what, id);
            return false;
        }

        parts[index] = cipher.Encrypt(plain);
        return true;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>The configured master key, resolved once (see <see cref="MerchantSecretCipher.ResolveMasterKey"/>).</summary>
public sealed record MerchantSecretMasterKey(byte[] Key);
