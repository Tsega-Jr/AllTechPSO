using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IApplicationService
{
    Task<IReadOnlyList<ApplicationDto>> ListAsync(Guid? developerId, CancellationToken ct = default);
    Task<ApplicationDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<ApplicationDto> CreateAsync(CreateApplicationRequest request, CancellationToken ct = default);
    Task<ApplicationDto> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken ct = default);
    Task<ApplicationDto> DeactivateAsync(Guid id, CancellationToken ct = default);
}