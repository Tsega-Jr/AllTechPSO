using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using AllTech.Merchants.Infrastructure.Enums;

namespace AllTech.Merchants.Implementation.DTOs;

public sealed record MerchantUserDto(
    Guid Id,
    Guid MerchantId,
    Guid? UserId,
    string Email,
    string? FullName,
    string? Phone,
    MerchantUserRole Role,
    MerchantUserStatus Status,
    bool IsHead,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc,
    string? InviteLink = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Permissions = null);

public sealed record InviteMerchantUserRequest(
    [param: Required, EmailAddress, StringLength(320)] string Email,
    [param: Required] MerchantUserRole Role,
    [param: StringLength(200)] string? FullName = null);

public sealed record ChangeMerchantUserRoleRequest(
    [param: Required] MerchantUserRole Role);

public sealed record ChangeMerchantUserPermissionsRequest(
    List<string>? Permissions = null,
    string? Encrypted = null,
    string? EncryptedPermissions = null);

public sealed record UserPermissionsDto(
    Guid Id,
    MerchantUserRole Role,
    string EncryptedPermissions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Permissions = null)
{
    public string Encrypted => EncryptedPermissions;
}

public sealed record MyPermissionsDto(
    MerchantUserRole Role,
    string? Encrypted = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Permissions = null)
{
    public string? EncryptedPermissions => Encrypted;

    public MyPermissionsDto(MerchantUserRole role, IReadOnlyList<string> permissions)
        : this(role, null, permissions)
    {
    }
}

public sealed record ValidateInvitationResponse(
    string Email,
    MerchantUserRole Role,
    string MerchantName,
    string? FullName);

public sealed record AcceptMerchantInviteRequest(
    [param: Required] string Token,
    [param: Required, StringLength(200)] string FullName,
    [param: Required, StringLength(64)] string Phone,
    [param: Required, DataType(DataType.Password), StringLength(512)] string Password)
{
    public override string ToString()
    {
        var maskedPhone = AllTech.Merchants.Implementation.Services.DataMaskingHelper.MaskPhone(Phone);
        return $"AcceptMerchantInviteRequest {{ Token = [REDACTED], FullName = {FullName}, Phone = {maskedPhone}, Password = [REDACTED] }}";
    }
}
