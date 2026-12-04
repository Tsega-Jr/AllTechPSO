using AllTech.Merchants.Infrastructure.Enums.Developers;

using AllTech.Shared.Models;
namespace AllTech.Merchants.Infrastructure.Models.Developers;

public class Developer : BaseEntity
{
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? CompanyName { get; set; }
    public string? ContactPhone { get; set; }
    public DeveloperStatus Status { get; set; } = DeveloperStatus.PendingVerification;
    public bool MfaEnabled { get; set; }
    public DateTime? VerifiedAtUtc { get; set; }
}