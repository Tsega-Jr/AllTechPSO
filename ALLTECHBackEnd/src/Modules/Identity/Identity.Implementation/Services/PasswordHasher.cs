using AllTech.Shared.Http;
using System.Security.Cryptography;
using AllTech.Identity.Implementation.Interfaces;

namespace AllTech.Identity.Implementation.Services;

/// <summary>
/// PBKDF2-SHA256 password hasher. Format: PBKDF2-SHA256$iterations$salt$hash.
/// Deliberately dependency-free and validated with a constant-time comparison.
/// </summary>
public class PasswordHasher : IPasswordHasher
{
    private const string Scheme = "PBKDF2-SHA256";
    private const int DefaultIterations = 100_000;
    private const int SaltSize = 16;
    private const int KeySize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(
            password,
            salt,
            DefaultIterations,
            HashAlgorithmName.SHA256,
            KeySize);

        return $"{Scheme}${DefaultIterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    public bool Verify(string password, string? hash)
    {
        if (string.IsNullOrEmpty(hash))
        {
            return false;
        }

        try
        {
            var parts = hash.Split('$');
            if (parts.Length != 4 || parts[0] != Scheme)
            {
                return false;
            }

            if (!int.TryParse(parts[1], out var iterations) || iterations < 1)
            {
                return false;
            }

            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                iterations,
                HashAlgorithmName.SHA256,
                expected.Length);

            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}