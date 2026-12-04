using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IApiLogService
{
    Task<IReadOnlyList<ApiLogEntryDto>> ListAsync(Guid apiKeyId, int page = 1, int pageSize = 20, CancellationToken ct = default);

    Task<IReadOnlyList<DeveloperApiCallDto>> GetLogsAsync(
        Guid userId,
        string? method = null,
        int? statusCode = null,
        string? environment = null,
        int take = 50,
        CancellationToken ct = default);
}