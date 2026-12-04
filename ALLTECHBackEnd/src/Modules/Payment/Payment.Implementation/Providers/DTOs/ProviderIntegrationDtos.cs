using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record ProviderIntegrationDto(Guid Id, string ProviderCode, string DisplayName, ProviderType ProviderType, IntegrationStatus Status, bool IsConfigured);

public sealed record CreateProviderIntegrationRequest(string ProviderCode, string DisplayName, ProviderType ProviderType, string? BaseUrl);