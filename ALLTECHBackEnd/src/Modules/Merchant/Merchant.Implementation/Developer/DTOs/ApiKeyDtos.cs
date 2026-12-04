using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record ApiKeyDto(
    Guid Id,
    Guid ApplicationId,
    string Environment,
    string PublicKey,
    string SecretKeyHash,
    ApiKeyStatus Status,
    DateTime ExpiresAtUtc);

public sealed record CreateApiKeyRequest(
    Guid ApplicationId,
    string Environment);

public sealed record RotateApiKeyRequest(
    Guid ApiKeyId);

public sealed record MerchantApiKeyDto(
    Guid Id,
    Guid ApplicationId,
    string Environment,
    string PublicKey,
    string SecretKeyMasked,
    string? SecretKey,
    ApiKeyStatus Status,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc);

public sealed record RegenerateMerchantApiKeyRequest(
    string? Environment,
    string? KeyType = null);

public sealed record RotateMerchantApiKeyRequest(
    int? GracePeriodHours = null,
    string? NewName = null);

public sealed record RevokeMerchantApiKeyRequest(
    string? Reason = null);

public sealed record MerchantApiKeyItemDto(
    Guid Id,
    string Name,
    string Environment,
    string KeyPrefix,
    string SecretKeyMasked,
    string? PublicKey,
    ApiKeyStatus Status,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAtUtc,
    DateTime? RevokedAtUtc,
    DateTime? LastUsedAtUtc,
    bool IsInGracePeriod,
    int? RemainingGraceHours);
