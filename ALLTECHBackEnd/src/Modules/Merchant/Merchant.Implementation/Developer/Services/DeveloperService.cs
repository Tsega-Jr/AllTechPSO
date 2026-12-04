using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class DeveloperService : IDeveloperService
{
    public Task<IReadOnlyList<DeveloperDto>> ListAsync(CancellationToken ct = default) => throw new NotImplementedException();

    public Task<DeveloperDto> GetAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<DeveloperDto> RegisterAsync(RegisterDeveloperRequest request, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<DeveloperDto> UpdateProfileAsync(Guid id, UpdateDeveloperProfileRequest request, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<DeveloperDto> ActivateAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<DeveloperDto> DeactivateAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
}