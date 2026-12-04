using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IDeveloperService
{
    Task<IReadOnlyList<DeveloperDto>> ListAsync(CancellationToken ct = default);
    Task<DeveloperDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<DeveloperDto> RegisterAsync(RegisterDeveloperRequest request, CancellationToken ct = default);
    Task<DeveloperDto> UpdateProfileAsync(Guid id, UpdateDeveloperProfileRequest request, CancellationToken ct = default);
    Task<DeveloperDto> ActivateAsync(Guid id, CancellationToken ct = default);
    Task<DeveloperDto> DeactivateAsync(Guid id, CancellationToken ct = default);
}