using System.Text.Json;
using System.Text.RegularExpressions;

namespace AllTech.Shared.Audit;

/// <summary>
/// Masks sensitive fields in JSON before writing to the audit log.
/// Never write passwords, tokens, secret values, full phone numbers or national IDs.
/// </summary>
public static class AuditMaskingHelper
{
    private static readonly HashSet<string> SensitiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password", "passwordHash", "token", "accessToken", "refreshToken",
        "secret", "secretValue", "apiKey", "apiSecret", "privateKey",
        "nationalId", "tin", "pan", "cardNumber", "cvv", "pin",
        "resetToken", "verificationCode", "otpCode"
    };

    private static readonly Regex PhonePattern = new(@"\b(2519\d{8}|09\d{8}|\+2519\d{8})\b", RegexOptions.Compiled);

    public static string? MaskJson(object? value)
    {
        if (value is null) return null;
        try
        {
            var json = value is string s ? s : JsonSerializer.Serialize(value);
            using var doc = JsonDocument.Parse(json);
            var masked = MaskElement(doc.RootElement);
            return JsonSerializer.Serialize(masked);
        }
        catch
        {
            return "[unserializable]";
        }
    }

    private static object? MaskElement(JsonElement el)
    {
        return el.ValueKind switch
        {
            JsonValueKind.Object => MaskObject(el),
            JsonValueKind.Array  => el.EnumerateArray().Select(MaskElement).ToList(),
            JsonValueKind.String => MaskString(el.GetString()),
            _                    => JsonSerializer.Deserialize<object>(el.GetRawText())
        };
    }

    private static Dictionary<string, object?> MaskObject(JsonElement el)
    {
        var result = new Dictionary<string, object?>();
        foreach (var prop in el.EnumerateObject())
        {
            result[prop.Name] = SensitiveKeys.Contains(prop.Name)
                ? "***"
                : MaskElement(prop.Value);
        }
        return result;
    }

    private static string? MaskString(string? value)
    {
        if (value is null) return null;
        // Mask phone numbers: keep first 4 and last 2 digits
        return PhonePattern.Replace(value, m =>
        {
            var digits = Regex.Replace(m.Value, @"\D", "");
            return digits.Length >= 6
                ? digits[..4] + "****" + digits[^2..]
                : "****";
        });
    }
}
