using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IProviderEndpointService
{
    Task<IReadOnlyList<ProviderEndpointDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default);
    Task<ProviderEndpointDto> UpsertAsync(Guid providerIntegrationId, UpsertProviderEndpointRequest request, CancellationToken ct = default);
    Task DeactivateAsync(Guid id, CancellationToken ct = default);
}