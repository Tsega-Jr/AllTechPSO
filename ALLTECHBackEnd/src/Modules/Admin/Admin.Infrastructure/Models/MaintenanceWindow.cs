using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

public class MaintenanceWindow : BaseEntity
{
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public string Scope { get; set; } = "platform";
    public string Message { get; set; } = string.Empty;
    public Guid? CreatedBy { get; set; }
}
