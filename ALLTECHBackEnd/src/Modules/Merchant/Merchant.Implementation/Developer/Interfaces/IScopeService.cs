using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IScopeService
{
    Task<IReadOnlyList<ScopeDto>> ListAsync(CancellationToken ct = default);
}