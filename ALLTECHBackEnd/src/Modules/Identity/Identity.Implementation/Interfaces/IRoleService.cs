using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;

namespace AllTech.Identity.Implementation.Interfaces;

public interface IRoleService
{
    Task<IReadOnlyList<RoleDto>> ListAsync(CancellationToken ct = default);
    Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<RoleDetailDto> CreateAsync(Actor actor, CreateRoleRequest request, CancellationToken ct = default);
    Task<RoleDetailDto> UpdateAsync(Actor actor, Guid id, UpdateRoleRequest request, CancellationToken ct = default);
    Task AssignPermissionsAsync(Actor actor, Guid id, AssignPermissionsRequest request, CancellationToken ct = default);
    Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default);
}

public interface IPermissionService
{
    Task<IReadOnlyList<PermissionDto>> ListAsync(CancellationToken ct = default);
    Task<PermissionDto> CreateAsync(Actor actor, CreatePermissionRequest request, CancellationToken ct = default);
    Task<PermissionDto> UpdateAsync(Actor actor, Guid id, UpdatePermissionRequest request, CancellationToken ct = default);
    Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default);
}