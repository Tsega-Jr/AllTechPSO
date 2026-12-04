using System.Text;
using AllTech.Shared.Exceptions;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// Normalization and validation for the phone-number login username. Canonical
/// form is the international number as plain digits (e.g. '251913040250').
/// A leading '+' is permitted only at the very beginning (before phone digits).
/// Any other non-phone characters (e.g. '/', '@', letters, secondary '+') are strictly invalid.
/// A national-format number with a leading '0' (e.g. '0913040250') is converted to
/// the international form ('251913040250') so both spellings identify the same user.
/// </summary>
public static class PhoneRules
{
    public static string Normalize(string? phone)
    {
        var value = phone?.Trim() ?? string.Empty;
        if (value.Length == 0)
        {
            return string.Empty;
        }

        // '+' is only allowed as the very first character (before the digits)
        int startIndex = 0;
        if (value[0] == '+')
        {
            startIndex = 1;
        }

        // If it was just "+" with no digits, it's invalid
        if (startIndex == value.Length)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(value.Length);
        for (int i = startIndex; i < value.Length; i++)
        {
            char ch = value[i];
            if (char.IsAsciiDigit(ch))
            {
                builder.Append(ch);
            }
            else if (ch == ' ' || ch == '-' || ch == '(' || ch == ')')
            {
                // Optional standard formatting separators between digits
                continue;
            }
            else
            {
                // Any other characters (e.g. '/', '@', letters, secondary '+') are strictly invalid
                return string.Empty;
            }
        }

        var digits = builder.ToString();
        if (digits.Length == 0)
        {
            return string.Empty;
        }

        if (digits[0] == '0')
        {
            // National format ('0913....'): drop the trunk prefix and prepend
            // the Ethiopian country code so it matches the international form.
            var national = digits.TrimStart('0');
            digits = national.Length > 0 ? "251" + national : string.Empty;
        }

        return digits;
    }

    public static bool IsValid(string? phone)
    {
        var normalized = Normalize(phone);
        return normalized.Length is >= 7 and <= 16 &&
               normalized.All(char.IsAsciiDigit);
    }

    public static string RequireValid(string? phone)
    {
        var normalized = Normalize(phone);
        if (!IsValid(phone))
        {
            throw new DomainException(
                400,
                "user.phone_invalid",
                "A valid phone number is required (7-16 digits, optional leading '+', no invalid characters).");
        }

        return normalized;
    }
}