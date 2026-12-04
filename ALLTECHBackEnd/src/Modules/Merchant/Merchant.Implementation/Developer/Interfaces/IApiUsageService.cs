using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IApiUsageService
{
    Task<IReadOnlyList<ApiUsageDto>> ListAsync(Guid apiKeyId, CancellationToken ct = default);
}