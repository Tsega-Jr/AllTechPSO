using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IMerchantIntegrationService
{
    Task<IReadOnlyList<MerchantIntegrationDto>> ListAsync(Guid? merchantId, CancellationToken ct = default);
    Task<MerchantIntegrationDto?> GetAsync(Guid id, CancellationToken ct = default);
    Task<MerchantIntegrationDto> CreateAsync(CreateMerchantIntegrationRequest request, CancellationToken ct = default);
    Task DeactivateAsync(Guid id, CancellationToken ct = default);
}