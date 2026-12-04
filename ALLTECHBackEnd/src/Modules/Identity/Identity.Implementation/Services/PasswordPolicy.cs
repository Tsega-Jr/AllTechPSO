using AllTech.Shared.Http;
using System.Text.RegularExpressions;
using AllTech.Shared.Exceptions;

namespace AllTech.Identity.Implementation.Services;

public static partial class PasswordPolicy
{
    public const int MinLength = 10;
    public const int MaxLength = 128;

    [GeneratedRegex(@"[A-Z]")]
    private static partial Regex UppercaseRegex();

    [GeneratedRegex(@"[a-z]")]
    private static partial Regex LowercaseRegex();

    [GeneratedRegex(@"[0-9]")]
    private static partial Regex DigitRegex();

    [GeneratedRegex(@"[^A-Za-z0-9]")]
    private static partial Regex SymbolRegex();

    /// <summary>Validates a password and throws a 400 DomainException with a safe reason on failure.</summary>
    public static void EnsureValid(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinLength || password.Length > MaxLength)
        {
            throw new DomainException(
                400,
                "password.weak",
                $"Password must be between {MinLength} and {MaxLength} characters.");
        }

        if (!UppercaseRegex().IsMatch(password) ||
            !LowercaseRegex().IsMatch(password) ||
            !DigitRegex().IsMatch(password) ||
            !SymbolRegex().IsMatch(password))
        {
            throw new DomainException(
                400,
                "password.weak",
                "Password must contain upper case, lower case, a number and a symbol.");
        }
    }
}