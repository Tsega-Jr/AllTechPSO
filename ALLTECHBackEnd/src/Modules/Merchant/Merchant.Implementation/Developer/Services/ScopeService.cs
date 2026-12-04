using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class ScopeService : IScopeService
{
    public Task<IReadOnlyList<ScopeDto>> ListAsync(CancellationToken ct = default) => throw new NotImplementedException();
}