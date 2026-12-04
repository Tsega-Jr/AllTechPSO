using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Shared.Enums;

namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record MerchantIntegrationDto(Guid Id, Guid MerchantId, string Name, AppEnvironment Environment, IntegrationStatus Status, string? PaymentMethods);

public sealed record CreateMerchantIntegrationRequest(Guid MerchantId, string Name, AppEnvironment Environment, string? PaymentMethods);