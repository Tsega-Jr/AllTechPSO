using AllTech.Payments.Implementation.Providers.DTOs;

namespace AllTech.Payments.Implementation.Providers.Interfaces;

public interface IProviderCredentialService
{
    Task<IReadOnlyList<ProviderCredentialDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default);
    Task CreateAsync(CreateProviderCredentialRequest request, CancellationToken ct = default);
    Task RotateAsync(Guid id, RotateProviderCredentialRequest request, CancellationToken ct = default);
    Task DeactivateAsync(Guid id, CancellationToken ct = default);
}