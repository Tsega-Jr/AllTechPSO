using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AllTech.Shared.Security;

/// <summary>
/// Cryptographic security and environment boundary enforcement for Webhooks.
/// Ensures separate signing secrets (whsec_live_ vs whsec_test_), replay-attack protection,
/// constant-time signature verification, and mandatory environment tagging.
/// </summary>
public static class WebhookSecurity
{
    public const string SecretLivePrefix = "whsec_live_";
    public const string SecretTestPrefix = "whsec_test_";

    public const string HeaderSignature = "X-AllTech-Signature";
    public static readonly TimeSpan DefaultTolerance = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Generates a cryptographically secure webhook signing secret prefixed by whsec_live_ or whsec_test_.
    /// </summary>
    public static string GenerateSigningSecret(bool isSandbox, int byteLength = 24)
    {
        var prefix = isSandbox ? SecretTestPrefix : SecretLivePrefix;
        var randomBytes = new byte[byteLength];
        RandomNumberGenerator.Fill(randomBytes);
        var randomHex = Convert.ToHexString(randomBytes).ToLowerInvariant();
        return $"{prefix}{randomHex}";
    }

    /// <summary>
    /// Checks whether a webhook signing secret belongs to Sandbox mode.
    /// </summary>
    public static bool IsSandboxSecret(string secret)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new ArgumentException("Secret cannot be empty.", nameof(secret));
        }

        var trimmed = secret.Trim();
        if (trimmed.StartsWith(SecretTestPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (trimmed.StartsWith(SecretLivePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        throw new FormatException($"Invalid signing secret prefix. Webhook secrets must start with '{SecretLivePrefix}' or '{SecretTestPrefix}'.");
    }

    /// <summary>
    /// Computes the HMAC-SHA256 signature for the given payload and timestamp.
    /// Formatted as: HMAC-SHA256("{timestamp}.{payload}", secret)
    /// </summary>
    public static string ComputeSignature(string payload, string secret, long timestamp)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            throw new ArgumentException("Signing secret cannot be empty.", nameof(secret));
        }

        var signedPayload = $"{timestamp}.{payload}";
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var payloadBytes = Encoding.UTF8.GetBytes(signedPayload);

        var hashBytes = HMACSHA256.HashData(keyBytes, payloadBytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    /// <summary>
    /// Formats the header value: "t={timestamp},v1={signature}"
    /// </summary>
    public static string FormatSignatureHeader(long timestamp, string signature)
    {
        return $"t={timestamp},v1={signature}";
    }

    /// <summary>
    /// Verifies a webhook signature using constant-time comparison and timestamp tolerance check.
    /// Returns true if valid, false if invalid or expired.
    /// </summary>
    public static bool VerifySignature(
        string payload,
        string? signatureHeader,
        string secret,
        TimeSpan? tolerance = null)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader) || string.IsNullOrWhiteSpace(secret))
        {
            return false;
        }

        if (!TryParseSignatureHeader(signatureHeader, out var timestamp, out var actualSignature))
        {
            return false;
        }

        // Validate timestamp to prevent replay attacks
        var maxAge = tolerance ?? DefaultTolerance;
        var eventTime = DateTimeOffset.FromUnixTimeSeconds(timestamp);
        var currentTime = DateTimeOffset.UtcNow;

        if (currentTime - eventTime > maxAge || eventTime - currentTime > maxAge)
        {
            return false; // Timestamp is too old or in the future
        }

        var expectedSignature = ComputeSignature(payload, secret, timestamp);

        var actualBytes = Encoding.UTF8.GetBytes(actualSignature);
        var expectedBytes = Encoding.UTF8.GetBytes(expectedSignature);

        if (actualBytes.Length != expectedBytes.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(actualBytes, expectedBytes);
    }

    /// <summary>
    /// Parses an X-AllTech-Signature header value into timestamp and v1 signature components.
    /// </summary>
    public static bool TryParseSignatureHeader(string headerValue, out long timestamp, out string signature)
    {
        timestamp = 0;
        signature = string.Empty;

        var parts = headerValue.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            var kv = part.Split('=', 2);
            if (kv.Length != 2) continue;

            if (kv[0] == "t" && long.TryParse(kv[1], out var parsedTime))
            {
                timestamp = parsedTime;
            }
            else if (kv[0] == "v1")
            {
                signature = kv[1];
            }
        }

        return timestamp > 0 && !string.IsNullOrWhiteSpace(signature);
    }

    /// <summary>
    /// Enforces the mandatory "livemode" boolean property at the root of any webhook JSON payload.
    /// </summary>
    public static string EnsureLivemodeInPayload(string jsonPayload, bool isSandbox)
    {
        try
        {
            var node = JsonNode.Parse(jsonPayload);
            if (node is JsonObject obj)
            {
                obj["livemode"] = !isSandbox;
                return obj.ToJsonString();
            }
        }
        catch
        {
            // If raw string parsing fails, return as-is
        }

        return jsonPayload;
    }

    /// <summary>
    /// Recursively redacts sensitive values (passwords, tokens, API keys, card numbers, cvvs, secrets)
    /// from a JSON payload before exposing it in merchant audit or delivery history views.
    /// </summary>
    public static string MaskSensitivePayload(string? jsonPayload)
    {
        if (string.IsNullOrWhiteSpace(jsonPayload))
        {
            return "{}";
        }

        try
        {
            var node = JsonNode.Parse(jsonPayload);
            if (node is not null)
            {
                MaskNode(node);
                return node.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                });
            }
        }
        catch
        {
            // If parsing fails, return as-is
        }

        return jsonPayload;
    }

    private static void MaskNode(JsonNode node)
    {
        if (node is JsonObject obj)
        {
            var propertyNames = obj.Select(kv => kv.Key).ToList();
            foreach (var prop in propertyNames)
            {
                var val = obj[prop];
                if (val is null) continue;

                if (IsSensitiveKey(prop))
                {
                    if (val is JsonValue)
                    {
                        var strVal = val.ToString();
                        obj[prop] = MaskValue(strVal);
                    }
                    else
                    {
                        MaskNode(val);
                    }
                }
                else
                {
                    MaskNode(val);
                }
            }
        }
        else if (node is JsonArray arr)
        {
            foreach (var item in arr)
            {
                if (item is not null)
                {
                    MaskNode(item);
                }
            }
        }
    }

    private static bool IsSensitiveKey(string key)
    {
        var lower = key.ToLowerInvariant();
        return lower.Contains("secret")
            || lower.Contains("token")
            || lower.Contains("password")
            || lower.Contains("apikey")
            || lower.Contains("api_key")
            || lower.Contains("card")
            || lower.Contains("pan")
            || lower.Contains("cvv")
            || lower.Contains("pin")
            || lower.Contains("credential")
            || lower.Contains("private_key")
            || lower.Contains("privatekey")
            || lower.Contains("authorization");
    }

    private static string MaskValue(string value)
    {
        if (string.IsNullOrEmpty(value)) return "••••";
        if (value.Length <= 4) return "••••";
        if (value.StartsWith("whsec_", StringComparison.OrdinalIgnoreCase))
        {
            return value[..Math.Min(11, value.Length)] + "••••••••••••••••••••••••••••••••";
        }
        return value[..Math.Min(2, value.Length)] + "••••••••" + value[^Math.Min(2, value.Length)..];
    }
}

