using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record ProviderCredentialDto(Guid Id, Guid ProviderIntegrationId, CredentialType CredentialType, string Name, bool IsActive, DateTime? ExpiresAtUtc, DateTime? LastRotatedAtUtc);

public sealed record CreateProviderCredentialRequest(Guid ProviderIntegrationId, CredentialType CredentialType, string Name, string Secret);

public sealed record RotateProviderCredentialRequest(string NewSecret);