using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IIntegrationHealthService
{
    Task<IReadOnlyList<IntegrationHealthDto>> ListProviderHealthAsync(CancellationToken ct = default);
    Task<IReadOnlyList<IntegrationHealthDto>> ListMerchantHealthAsync(CancellationToken ct = default);
    Task<IntegrationHealthDto> RunCheckAsync(Guid integrationId, CancellationToken ct = default);
}