using System.Security.Cryptography;
using System.Text;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// SHA-256 payload hashing for the append-only TransactionEvent log
/// (PAY-01-T09). The hash is stored alongside the payload so any later
/// tampering with the row is detectable.
/// </summary>
public static class TransactionEventHasher
{
    /// <summary>Lowercase hex SHA-256 (64 chars) of the exact payload bytes.</summary>
    public static string Compute(string payloadJson)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(payloadJson));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
