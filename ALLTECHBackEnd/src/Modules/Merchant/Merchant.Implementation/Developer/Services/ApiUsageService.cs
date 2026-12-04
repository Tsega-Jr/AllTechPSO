using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class ApiUsageService : IApiUsageService
{
    public Task<IReadOnlyList<ApiUsageDto>> ListAsync(Guid apiKeyId, CancellationToken ct = default) => throw new NotImplementedException();
}