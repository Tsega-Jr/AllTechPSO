using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Shared.Enums;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class ApplicationEnvironment : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public AppEnvironment Environment { get; set; }
    public bool IsDefault { get; set; }
    public string? EndpointBaseUrl { get; set; }
    public bool IsActive { get; set; } = true;
}