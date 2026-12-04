using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Shared.Enums;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class DeveloperApplication : BaseEntity
{
    public Guid DeveloperId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string ApplicationType { get; set; } = string.Empty;
    public AppEnvironment Environment { get; set; } = AppEnvironment.Development;
    public bool IsActive { get; set; } = true;
    public string? CallbackUrl { get; set; }
}