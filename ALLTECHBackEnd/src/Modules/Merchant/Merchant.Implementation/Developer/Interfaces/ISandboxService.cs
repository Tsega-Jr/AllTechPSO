using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface ISandboxService
{
    Task<SandboxAccountDto> GetAccountAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<SandboxTransactionDto>> ListTransactionsAsync(Guid userId, CancellationToken ct = default);
    Task<SandboxResponse> ExecuteAsync(Guid userId, SandboxRequest request, CancellationToken ct = default);
    Task<ResetSandboxResultDto> ResetSandboxDataAsync(Guid userId, CancellationToken ct = default);
}