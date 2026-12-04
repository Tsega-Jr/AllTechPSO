using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;

namespace AllTech.Identity.Implementation.Interfaces;

public interface IUserService
{
    Task<PagedResult<UserDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        Guid? roleId,
        string? type,
        string? status,
        string? excludeType,
        CancellationToken ct = default);
    Task<UserDetailDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<UserDetailDto> CreateAsync(Actor actor, CreateUserRequest request, CancellationToken ct = default);
    Task<UserDetailDto> UpdateAsync(Actor actor, Guid id, UpdateUserRequest request, CancellationToken ct = default);
    Task ResetPasswordAsync(Actor actor, Guid id, ResetPasswordRequest request, CancellationToken ct = default);
    Task AssignRolesAsync(Actor actor, Guid id, AssignRolesRequest request, CancellationToken ct = default);
    Task DeleteAsync(Actor actor, Guid id, CancellationToken ct = default);

    /// <summary>Removes another user's MFA (lost device). They must set it up again at next login.</summary>
    Task ResetMfaAsync(Actor actor, Guid id, CancellationToken ct = default);
}