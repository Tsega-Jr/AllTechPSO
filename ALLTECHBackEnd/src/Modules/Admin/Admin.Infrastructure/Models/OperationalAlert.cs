using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

public class OperationalAlert : BaseEntity
{
    public string AlertType { get; set; } = string.Empty;
    /// <summary>info | warning | critical</summary>
    public string Severity { get; set; } = "info";
    public string? Source { get; set; }
    public string Message { get; set; } = string.Empty;
    /// <summary>JSON payload with alert details.</summary>
    public string? Payload { get; set; }
    /// <summary>open | acknowledged | resolved</summary>
    public string Status { get; set; } = "open";
    public DateTime? ResolvedAtUtc { get; set; }
}
