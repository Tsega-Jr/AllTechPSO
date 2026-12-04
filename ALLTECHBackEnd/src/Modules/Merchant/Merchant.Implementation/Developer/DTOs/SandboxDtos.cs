using AllTech.Shared.Http;
namespace AllTech.Merchants.Implementation.Developer.DTOs;

public sealed record SandboxAccountDto(
    Guid Id,
    Guid DeveloperId,
    string Environment,
    decimal Balance,
    string Status);

public sealed record SandboxTransactionDto(
    Guid Id,
    Guid SandboxAccountId,
    string Scenario,
    decimal Amount,
    string Status,
    DateTime OccurredAtUtc);

public sealed record SandboxRequest(
    string Method,
    string Path,
    string? Body);

public sealed record SandboxResponse(
    string StatusCode,
    string Body,
    IReadOnlyDictionary<string, string>? Headers = null,
    long ElapsedMilliseconds = 0,
    string? Outcome = "Success");

public sealed record ResetSandboxResultDto(
    bool Success,
    string Message,
    int ClearedTransactionsCount,
    DateTime ResetAtUtc);


public sealed record SavedConsoleRequestDto(
    string Id,
    string Name,
    string Method,
    string Path,
    string Body,
    DateTime CreatedAtUtc);