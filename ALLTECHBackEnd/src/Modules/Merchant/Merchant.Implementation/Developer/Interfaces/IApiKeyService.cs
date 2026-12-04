using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IApiKeyService
{
    Task<MerchantApiKeyDto> GetActiveKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default);
    Task<MerchantApiKeyDto> RegenerateKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default);
    Task<MerchantApiKeyDto> RegeneratePublicKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default);

    Task<IReadOnlyList<MerchantApiKeyItemDto>> ListMerchantKeysAsync(Guid userId, string? environment = null, CancellationToken ct = default);
    Task<MerchantApiKeyDto> RotateMerchantKeyAsync(Guid userId, Guid keyId, RotateMerchantApiKeyRequest? request = null, CancellationToken ct = default);
    Task<MerchantApiKeyItemDto> RevokeMerchantKeyAsync(Guid userId, Guid keyId, RevokeMerchantApiKeyRequest? request = null, CancellationToken ct = default);
    Task<int> ProcessAutomaticKeyRotationAsync(CancellationToken ct = default);

    Task<IReadOnlyList<ApiKeyDto>> ListAsync(Guid applicationId, CancellationToken ct = default);
    Task<ApiKeyDto> CreateAsync(CreateApiKeyRequest request, CancellationToken ct = default);
    Task<ApiKeyDto> RotateAsync(RotateApiKeyRequest request, CancellationToken ct = default);
    Task<ApiKeyDto> RevokeAsync(Guid id, CancellationToken ct = default);
    Task<ApiKeyDto> ExpireAsync(Guid id, CancellationToken ct = default);
}