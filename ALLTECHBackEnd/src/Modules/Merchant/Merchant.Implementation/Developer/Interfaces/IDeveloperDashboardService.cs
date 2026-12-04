using AllTech.Merchants.Implementation.Developer.DTOs;

namespace AllTech.Merchants.Implementation.Developer.Interfaces;

public interface IDeveloperDashboardService
{
    Task<DeveloperDashboardDto> GetDashboardAsync(
        Guid userId,
        string? environment = null,
        CancellationToken ct = default);

    Task<DeveloperDashboardDto> SimulateCallAsync(
        Guid userId,
        SimulateDeveloperCallRequest? request = null,
        CancellationToken ct = default);
}
