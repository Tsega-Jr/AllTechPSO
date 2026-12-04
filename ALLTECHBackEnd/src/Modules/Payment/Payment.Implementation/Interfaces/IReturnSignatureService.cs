using System;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

/// <summary>
/// Signs merchant return URLs for payment outcomes (CHK-01-T04, KI-13).
/// The merchant receives query params that are cryptographically bound to the
/// payment result, so "never trust client" holds: the signature can only be
/// produced by the backend holding the merchant signing secret.
/// </summary>
public interface IReturnSignatureService
{
    /// <summary>
    /// HMAC-SHA256 over the canonical string "{paymentId}.{status}.{ts}" using
    /// the merchant signing secret. Returns lowercase hex (64 chars).
    /// </summary>
    string ComputeSignature(Guid intentId, string status, long timestampUnixSeconds, string signingSecret);

    /// <summary>
    /// Builds the full signed return URL by appending paymentId, status, ts and
    /// sig query params. Returns null when returnUrl is absent or not a safe
    /// absolute http(s) URL (javascript:, data:, relative URLs are refused).
    /// </summary>
    string? BuildSignedReturnUrl(
        Guid intentId,
        string status,
        string? returnUrl,
        string signingSecret,
        long? timestampUnixSeconds = null);

    /// <summary>True when the timestamp is within ±<paramref name="toleranceSeconds"/> of now (replay window).</summary>
    bool IsTimestampValid(long timestampUnixSeconds, int toleranceSeconds = 300);
}
