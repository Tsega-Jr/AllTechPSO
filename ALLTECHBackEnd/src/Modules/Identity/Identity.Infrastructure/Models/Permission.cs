namespace AllTech.Identity.Infrastructure.Models;

public class Permission : BaseEntity
{
    public string Code { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsSystem { get; set; }
    public List<RolePermission> RolePermissions { get; set; } = [];
}