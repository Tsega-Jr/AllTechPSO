namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record ProviderEndpointDto(Guid Id, Guid ProviderIntegrationId, string Name, string Url, string HttpMethod, string Purpose, bool IsActive);

public sealed record UpsertProviderEndpointRequest(string Name, string Url, string HttpMethod, string Purpose);