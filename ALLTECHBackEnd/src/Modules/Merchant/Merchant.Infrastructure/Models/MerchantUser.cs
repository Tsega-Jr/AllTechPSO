using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Models;

namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// User belonging to an organization and optionally scoped to a specific merchant.
/// </summary>
public class MerchantUser : BaseEntity
{
    public Guid? OrganizationId { get; set; }
    public Guid? MerchantId { get; set; }

    /// <summary>
    /// Optional reference to the Identity module User identifier.
    /// </summary>
    public Guid? UserId { get; set; }

    public string Email { get; set; } = string.Empty;
    public string? PasswordHash { get; set; }
    public string? FullName { get; set; }
    public string? Phone { get; set; }
    public MerchantUserStatus Status { get; set; } = MerchantUserStatus.Active;
    public MerchantUserRole Role { get; set; } = MerchantUserRole.Owner;
    public bool IsHead { get; set; } = false;
    public string? InvitationToken { get; set; }
    public DateTime? InvitationExpiresAtUtc { get; set; }
    public Guid? InvitedByUserId { get; set; }
    public bool MfaEnabled { get; set; }
    public string? MfaMethod { get; set; }
    public DateTime? LastLoginAtUtc { get; set; }
}
