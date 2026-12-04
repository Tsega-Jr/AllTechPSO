namespace AllTech.Merchants.Implementation.Services;

/// <summary>
/// Cryptographic/privacy masking utilities for PII and financial identifiers.
/// Protects phone numbers, emails, and bank accounts in compliance views.
/// </summary>
public static class DataMaskingHelper
{
    public static string MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return string.Empty;
        }

        var trimmed = phone.Trim();
        if (trimmed.Length <= 4)
        {
            return new string('*', trimmed.Length);
        }

        // e.g. +251 91 123 4567 -> +251 91 *** 4567
        if (trimmed.Length >= 9)
        {
            var prefix = trimmed[..^5];
            var visiblePrefix = prefix.Length > 4 ? prefix[..^3] : prefix;
            var suffix = trimmed[^4..];
            return $"{visiblePrefix}***{suffix}";
        }

        return $"{trimmed[..2]}***{trimmed[^2..]}";
    }

    public static string MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return string.Empty;
        }

        var trimmed = email.Trim();
        var atIndex = trimmed.IndexOf('@');
        if (atIndex <= 1)
        {
            return "***" + (atIndex >= 0 ? trimmed[atIndex..] : string.Empty);
        }

        var localPart = trimmed[..atIndex];
        var domain = trimmed[atIndex..];

        if (localPart.Length <= 2)
        {
            return $"{localPart[0]}***{domain}";
        }

        return $"{localPart[0]}***{localPart[^1]}{domain}";
    }

    public static string MaskAccountNumber(string? accountNumber)
    {
        if (string.IsNullOrWhiteSpace(accountNumber))
        {
            return string.Empty;
        }

        var trimmed = accountNumber.Trim();
        if (trimmed.Length <= 4)
        {
            return new string('*', trimmed.Length);
        }

        if (trimmed.Length >= 8)
        {
            return $"{trimmed[..4]}****{trimmed[^4..]}";
        }

        return $"****{trimmed[^4..]}";
    }

    public static string RedactSecret(string? _) => "[REDACTED]";

    /// <summary>
    /// Decodes a base64 encoded credential (if provided by client for wire obfuscation) or returns the plaintext.
    /// </summary>
    public static string DecodeBase64OrPlain(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return value ?? string.Empty;
        var trimmed = value.Trim();

        // If it's already a standard phone number starting with '+', return it directly
        if (trimmed.StartsWith('+') && trimmed.Skip(1).All(c => char.IsDigit(c) || char.IsWhiteSpace(c) || c == '-'))
        {
            return trimmed;
        }

        try
        {
            var bytes = Convert.FromBase64String(trimmed);
            var decoded = System.Text.Encoding.UTF8.GetString(bytes);
            if (!string.IsNullOrWhiteSpace(decoded) && decoded.All(c => !char.IsControl(c)))
            {
                return decoded;
            }
        }
        catch { }
        return trimmed;
    }
}
