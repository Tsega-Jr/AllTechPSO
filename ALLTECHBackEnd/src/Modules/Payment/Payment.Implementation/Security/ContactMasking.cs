namespace AllTech.Payments.Implementation.Security;

/// <summary>
/// Masks customer contact fields for merchant-facing and internal list responses.
/// </summary>
public static class ContactMasking
{
    public static string? MaskPhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var trimmed = phone.Trim();
        if (trimmed.Length <= 4)
        {
            return new string('*', trimmed.Length);
        }

        if (trimmed.Length >= 9)
        {
            var prefix = trimmed[..^5];
            var visiblePrefix = prefix.Length > 4 ? prefix[..^3] : prefix;
            var suffix = trimmed[^4..];
            return $"{visiblePrefix}***{suffix}";
        }

        return $"{trimmed[..2]}***{trimmed[^2..]}";
    }

    public static string? MaskEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return null;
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
}
