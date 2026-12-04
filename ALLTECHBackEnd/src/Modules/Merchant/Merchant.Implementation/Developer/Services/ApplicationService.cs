using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class ApplicationService : IApplicationService
{
    public Task<IReadOnlyList<ApplicationDto>> ListAsync(Guid? developerId, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<ApplicationDto> GetAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<ApplicationDto> CreateAsync(CreateApplicationRequest request, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<ApplicationDto> UpdateAsync(Guid id, UpdateApplicationRequest request, CancellationToken ct = default) => throw new NotImplementedException();

    public Task<ApplicationDto> DeactivateAsync(Guid id, CancellationToken ct = default) => throw new NotImplementedException();
}