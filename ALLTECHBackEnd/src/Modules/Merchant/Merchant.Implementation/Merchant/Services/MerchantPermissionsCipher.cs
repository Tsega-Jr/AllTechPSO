using System.Security.Cryptography;
using System.Text;

namespace AllTech.Merchants.Implementation.Services;

/// <summary>
/// Cryptographically scrambles and encrypts effective permissions before sending to the client,
/// ensuring raw permission strings are not exposed in plaintext in browser DevTools network inspection.
/// </summary>
public static class MerchantPermissionsCipher
{
    private const string SecretKey = "AllTech_MERCHANT_PERM_CIPHER_KEY_2026";

    /// <summary>
    /// Encrypts the permissions list using a per-request salt-keyed stream cipher.
    /// Returns a Base64-encoded string containing [16-byte random salt] + [cipherBytes].
    /// </summary>
    public static string Encrypt(IEnumerable<string> permissions, Guid actorUserId)
    {
        var rawText = string.Join(",", permissions);
        var plainBytes = Encoding.UTF8.GetBytes(rawText);

        // 16 bytes cryptographically strong random salt
        var salt = RandomNumberGenerator.GetBytes(16);

        // Derive key = SHA256(SecretKey + ":" + actorUserId + ":" + hex(salt))
        var userStr = actorUserId.ToString("D").ToLowerInvariant();
        var keyInput = Encoding.UTF8.GetBytes($"{SecretKey}:{userStr}:{Convert.ToHexString(salt)}");
        var key = SHA256.HashData(keyInput);

        // Transform plaintext using RC4 keystream
        var cipherBytes = Transform(plainBytes, key);

        // Prepend salt (16 bytes) + cipherBytes
        var result = new byte[salt.Length + cipherBytes.Length];
        Buffer.BlockCopy(salt, 0, result, 0, salt.Length);
        Buffer.BlockCopy(cipherBytes, 0, result, salt.Length, cipherBytes.Length);

        return Convert.ToBase64String(result);
    }

    /// <summary>
    /// Decrypts a previously encrypted permissions payload.
    /// </summary>
    public static List<string> Decrypt(string base64Payload, Guid actorUserId)
    {
        if (string.IsNullOrWhiteSpace(base64Payload))
            return [];

        try
        {
            var combined = Convert.FromBase64String(base64Payload.Trim());
            if (combined.Length <= 16)
                return [];

            var salt = new byte[16];
            Buffer.BlockCopy(combined, 0, salt, 0, 16);

            var cipherBytes = new byte[combined.Length - 16];
            Buffer.BlockCopy(combined, 16, cipherBytes, 0, cipherBytes.Length);

            var userStr = actorUserId.ToString("D").ToLowerInvariant();
            var keyInput = Encoding.UTF8.GetBytes($"{SecretKey}:{userStr}:{Convert.ToHexString(salt)}");
            var key = SHA256.HashData(keyInput);

            var plainBytes = Transform(cipherBytes, key);
            var text = Encoding.UTF8.GetString(plainBytes);

            return text
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    private static byte[] Transform(byte[] data, byte[] key)
    {
        var s = new byte[256];
        for (int i = 0; i < 256; i++) s[i] = (byte)i;

        int j = 0;
        for (int i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }

        int x = 0, y = 0;
        var output = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            x = (x + 1) & 255;
            y = (y + s[x]) & 255;
            (s[x], s[y]) = (s[y], s[x]);
            output[i] = (byte)(data[i] ^ s[(s[x] + s[y]) & 255]);
        }
        return output;
    }
}
