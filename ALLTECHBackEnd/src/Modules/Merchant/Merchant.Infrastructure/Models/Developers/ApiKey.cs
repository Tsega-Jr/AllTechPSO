using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Shared.Enums;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class ApiKey : BaseEntity
{
    public Guid ApplicationId { get; set; }
    public string KeyLabel { get; set; } = string.Empty;
    public string KeyPrefix { get; set; } = string.Empty;
    public string KeyHash { get; set; } = string.Empty;
    public AppEnvironment Environment { get; set; } = AppEnvironment.Development;
    public ApiKeyStatus Status { get; set; } = ApiKeyStatus.Active;
    public DateTime? ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? RevokedReason { get; set; }
    public DateTime? LastUsedAtUtc { get; set; }
}