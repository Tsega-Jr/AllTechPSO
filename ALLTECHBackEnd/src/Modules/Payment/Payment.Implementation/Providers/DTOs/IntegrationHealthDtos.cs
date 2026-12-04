using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.Providers.DTOs;

public sealed record IntegrationHealthDto(
    Guid IntegrationId,
    IntegrationStatus Status,
    long? ResponseTimeMs,
    decimal SuccessRate,
    decimal FailureRate,
    decimal TimeoutRate,
    DateTime LastCheckedAtUtc);