namespace AllTech.Identity.Infrastructure.Models;

public class Role : BaseEntity
{
    /// <summary>platform | organization | merchant</summary>
    public string Scope { get; set; } = "platform";
    /// <summary>Unique code within scope, e.g. super_admin, merchant_owner.</summary>
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsSystem { get; set; }
    public List<UserRole> UserRoles { get; set; } = [];
    public List<RolePermission> RolePermissions { get; set; } = [];
}
