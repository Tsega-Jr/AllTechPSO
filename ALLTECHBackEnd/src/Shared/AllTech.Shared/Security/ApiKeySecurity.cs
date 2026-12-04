using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using AllTech.Shared.Enums;

namespace AllTech.Shared.Security;

/// <summary>
/// Cryptographic security and environment boundary enforcement for API keys.
/// Ensures standard key generation, hashing, and strict environment separation (sk_live_ vs sk_test_).
/// </summary>
public static class ApiKeySecurity
{
    public const string SecretLivePrefix = "sk_live_";
    public const string SecretTestPrefix = "sk_test_";
    public const string PublicLivePrefix = "pk_live_";
    public const string PublicTestPrefix = "pk_test_";

    public const string HeaderApiKey = "X-Api-Key";

    /// <summary>
    /// Generates a cryptographically secure random API key with the requested prefix.
    /// </summary>
    public static string GenerateKey(string prefix, int byteLength = 24)
    {
        if (string.IsNullOrWhiteSpace(prefix))
        {
            throw new ArgumentException("Prefix cannot be empty.", nameof(prefix));
        }

        var randomBytes = new byte[byteLength];
        RandomNumberGenerator.Fill(randomBytes);
        var randomHex = Convert.ToHexString(randomBytes).ToLowerInvariant();
        return $"{prefix}{randomHex}";
    }

    /// <summary>
    /// Generates a secret API key (sk_live_... or sk_test_...) with a 256-bit (32 bytes) cryptographically secure random secret.
    /// </summary>
    public static string GenerateSecretKey(bool isSandbox)
    {
        return GenerateKey(isSandbox ? SecretTestPrefix : SecretLivePrefix, 32);
    }

    /// <summary>
    /// Generates a public API key (pk_live_... or pk_test_...).
    /// </summary>
    public static string GeneratePublicKey(bool isSandbox)
    {
        return GenerateKey(isSandbox ? PublicTestPrefix : PublicLivePrefix, 24);
    }

    /// <summary>
    /// Computes a standard SHA-256 hash of the API key for safe database storage.
    /// </summary>
    public static string HashKey(string rawKey)
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            throw new ArgumentException("Key cannot be empty.", nameof(rawKey));
        }

        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes(rawKey));
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    /// <summary>
    /// Evaluates an API key's prefix and determines whether it belongs to Sandbox or Live environment.
    /// Returns true if the key is a test key, false if a live key.
    /// Throws FormatException if the key does not start with a recognized AllTech prefix.
    /// </summary>
    public static bool IsSandboxKey(string rawKey)
    {
        if (TryDetermineEnvironment(rawKey, out var isSandbox))
        {
            return isSandbox;
        }

        throw new FormatException($"Invalid API key prefix. API keys must start with '{SecretLivePrefix}', '{SecretTestPrefix}', '{PublicLivePrefix}', or '{PublicTestPrefix}'.");
    }

    /// <summary>
    /// Attempts to determine whether an API key belongs to Sandbox or Live mode without throwing.
    /// </summary>
    public static bool TryDetermineEnvironment(string? rawKey, out bool isSandbox)
    {
        isSandbox = false;
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            return false;
        }

        var trimmed = rawKey.Trim();

        if (trimmed.StartsWith(SecretTestPrefix, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith(PublicTestPrefix, StringComparison.OrdinalIgnoreCase))
        {
            isSandbox = true;
            return true;
        }

        if (trimmed.StartsWith(SecretLivePrefix, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith(PublicLivePrefix, StringComparison.OrdinalIgnoreCase))
        {
            isSandbox = false;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Maps an API key directly to an AppEnvironment enum.
    /// </summary>
    public static AppEnvironment GetEnvironmentFromKey(string rawKey)
    {
        return IsSandboxKey(rawKey) ? AppEnvironment.Development : AppEnvironment.Production;
    }

    /// <summary>
    /// Safely extracts an API key from incoming HTTP request headers (Authorization: Bearer sk_... or X-Api-Key).
    /// </summary>
    public static string? ExtractKeyFromRequest(HttpRequest request)
    {
        // 1. Check X-Api-Key header
        if (request.Headers.TryGetValue(HeaderApiKey, out var apiKeyHeader))
        {
            var key = apiKeyHeader.ToString().Trim();
            if (!string.IsNullOrEmpty(key))
            {
                return key;
            }
        }

        // 2. Check Authorization header (Bearer sk_...)
        if (request.Headers.TryGetValue("Authorization", out var authHeader))
        {
            var auth = authHeader.ToString().Trim();
            if (auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                var token = auth["Bearer ".Length..].Trim();
                if (token.StartsWith("sk_", StringComparison.OrdinalIgnoreCase) ||
                    token.StartsWith("pk_", StringComparison.OrdinalIgnoreCase))
                {
                    return token;
                }
            }
        }

        return null;
    }
}
