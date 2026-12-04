namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record ApiLogEntryDto(
    Guid Id,
    Guid ApiKeyId,
    string Method,
    string Path,
    int StatusCode,
    long DurationMs,
    string IpAddress,
    DateTime OccurredAtUtc);