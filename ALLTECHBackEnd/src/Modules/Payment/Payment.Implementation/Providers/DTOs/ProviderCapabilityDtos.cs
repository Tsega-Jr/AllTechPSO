using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record ProviderCapabilityDto(Guid Id, Guid ProviderIntegrationId, ProviderCapabilityType Capability, bool IsEnabled);

public sealed record SetProviderCapabilityRequest(ProviderCapabilityType Capability, bool IsEnabled);