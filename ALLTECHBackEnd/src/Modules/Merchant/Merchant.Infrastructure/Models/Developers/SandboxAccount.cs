using AllTech.Merchants.Infrastructure.Enums.Developers;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class SandboxAccount : BaseEntity
{
    public Guid DeveloperId { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime? ExpiresAtUtc { get; set; }
}