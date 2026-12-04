using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

public interface IMerchantUserService
{
    Task<IReadOnlyList<MerchantUserDto>> ListUsersAsync(Guid actorUserId, CancellationToken ct = default);

    Task<MyPermissionsDto> GetMyEffectivePermissionsAsync(Guid actorUserId, CancellationToken ct = default);

    Task<UserPermissionsDto> GetUserPermissionsAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        CancellationToken ct = default);

    Task<MerchantUserDto> InviteUserAsync(
        Guid actorUserId,
        string? actorEmail,
        string? ipAddress,
        InviteMerchantUserRequest request,
        CancellationToken ct = default);

    Task<MerchantUserDto> ChangeRoleAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        ChangeMerchantUserRoleRequest request,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MerchantUserDto> ChangePermissionsAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        IReadOnlyList<string> permissions,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MerchantUserDto> SetDepartmentHeadAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MerchantUserDto> RevokeUserAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<MerchantUserDto> ActivateUserAsync(
        Guid actorUserId,
        Guid targetMerchantUserId,
        string? ipAddress,
        CancellationToken ct = default);

    Task<ValidateInvitationResponse> ValidateInvitationAsync(string token, CancellationToken ct = default);

    Task<MerchantUserDto> AcceptInvitationAsync(
        AcceptMerchantInviteRequest request,
        string? ipAddress,
        CancellationToken ct = default);
}
