using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IProviderCapabilityService
{
    Task<IReadOnlyList<ProviderCapabilityDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default);
    Task SetAsync(Guid providerIntegrationId, SetProviderCapabilityRequest request, CancellationToken ct = default);
}