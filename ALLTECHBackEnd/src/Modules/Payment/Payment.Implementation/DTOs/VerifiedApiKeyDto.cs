using System;

namespace AllTech.Payments.Implementation.DTOs;

/// <summary>The merchant and mode a secret API key belongs to, as verified by the Merchant module.</summary>
public sealed record VerifiedApiKeyDto(Guid KeyId, Guid MerchantId, bool IsSandbox);

/// <summary>
/// Result of checking an API key: <see cref="Key"/> when valid; <see cref="Unavailable"/> when the
/// Merchant module couldn't be asked (the caller should retry, not be told the key is wrong).
/// </summary>
public sealed record ApiKeyVerificationResult(VerifiedApiKeyDto? Key, bool Unavailable)
{
    public static readonly ApiKeyVerificationResult Invalid = new(null, false);
    public static readonly ApiKeyVerificationResult CannotCheck = new(null, true);
}
