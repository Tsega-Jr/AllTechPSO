namespace AllTech.Admin.Implementation.Interfaces;

public record MaintenanceWindowDto(
    Guid Id,
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    string Scope,
    string Message,
    Guid? CreatedBy,
    DateTime CreatedAtUtc,
    bool IsActive
);

public record CreateMaintenanceWindowRequest(
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    string Scope,
    string Message
);

public record UpdateMaintenanceWindowRequest(
    DateTime StartsAtUtc,
    DateTime EndsAtUtc,
    string Scope,
    string Message
);

public interface IMaintenanceWindowService
{
    Task<IReadOnlyList<MaintenanceWindowDto>> ListAsync(bool? activeOnly, CancellationToken ct = default);
    Task<MaintenanceWindowDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<MaintenanceWindowDto> CreateAsync(Guid actorId, CreateMaintenanceWindowRequest request, CancellationToken ct = default);
    Task<MaintenanceWindowDto> UpdateAsync(Guid id, Guid actorId, UpdateMaintenanceWindowRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid id, CancellationToken ct = default);
    Task<MaintenanceWindowDto?> GetActiveAsync(CancellationToken ct = default);
}
