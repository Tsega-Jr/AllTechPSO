using System.Security.Cryptography;
using System.Text;

namespace AllTech.Payments.Implementation.Security;

/// <summary>
/// Encrypts payment intent IDs for hosted checkout URLs, so the raw intent ID never
/// appears in a link. AES-256-GCM with a random nonce per token; the key comes from
/// AllTech_CHECKOUT_LINK_KEY (base64, 32 bytes). Without the key, issuing links fails closed.
/// </summary>
public static class CheckoutLinkCipher
{
    public const string KeyEnvironmentVariable = "AllTech_CHECKOUT_LINK_KEY";

    private const int NonceSize = 12;
    private const int TagSize = 16;

    public static string Encrypt(Guid intentId)
    {
        var key = LoadKey();
        var plaintext = intentId.ToByteArray();
        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var cipher = new byte[plaintext.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plaintext, cipher, tag);

        var token = new byte[NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(nonce, 0, token, 0, NonceSize);
        Buffer.BlockCopy(tag, 0, token, NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, token, NonceSize + TagSize, cipher.Length);
        return Base64UrlEncode(token);
    }

    /// <summary>Returns the intent ID for a valid token, or null for anything that does not decrypt.</summary>
    public static Guid? TryDecrypt(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;

        byte[] data;
        try
        {
            data = Base64UrlDecode(token);
        }
        catch (FormatException)
        {
            return null;
        }

        if (data.Length != NonceSize + TagSize + 16) return null;

        var nonce = data.AsSpan(0, NonceSize).ToArray();
        var tag = data.AsSpan(NonceSize, TagSize).ToArray();
        var cipher = data.AsSpan(NonceSize + TagSize).ToArray();
        var plaintext = new byte[cipher.Length];

        try
        {
            using var aes = new AesGcm(LoadKey(), TagSize);
            aes.Decrypt(nonce, cipher, tag, plaintext);
        }
        catch (CryptographicException)
        {
            return null;
        }

        return new Guid(plaintext);
    }

    private static byte[] LoadKey()
    {
        var configured = Environment.GetEnvironmentVariable(KeyEnvironmentVariable);
        if (string.IsNullOrWhiteSpace(configured))
            throw new InvalidOperationException($"{KeyEnvironmentVariable} is not set; checkout links cannot be issued.");

        var key = Convert.FromBase64String(configured);
        if (key.Length != 32)
            throw new InvalidOperationException($"{KeyEnvironmentVariable} must be a base64 encoding of 32 bytes.");
        return key;
    }

    private static string Base64UrlEncode(byte[] data) =>
        Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var s = value.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
