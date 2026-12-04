using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IProviderIntegrationService
{
    Task<IReadOnlyList<ProviderIntegrationDto>> ListAsync(CancellationToken ct = default);
    Task<ProviderIntegrationDto?> GetAsync(Guid id, CancellationToken ct = default);
    Task<ProviderIntegrationDto> CreateAsync(CreateProviderIntegrationRequest request, CancellationToken ct = default);
    Task DeactivateAsync(Guid id, CancellationToken ct = default);
}