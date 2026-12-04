using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class RiskRule : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string RuleType { get; set; } = string.Empty;
    /// <summary>draft | active | disabled</summary>
    public string Status { get; set; } = "active";
    public int Priority { get; set; } = 100;
    /// <summary>approve | decline | review | step_up</summary>
    public string Action { get; set; } = string.Empty;
    public string Conditions { get; set; } = "{}";
    public Guid? MerchantId { get; set; }
}

public class SanctionsScreening : BaseEntity
{
    /// <summary>merchant | beneficial_owner | customer</summary>
    public string SubjectType { get; set; } = string.Empty;
    public Guid SubjectId { get; set; }
    public string? ScreeningProvider { get; set; }
    /// <summary>clear | match | possible_match | error</summary>
    public string Result { get; set; } = string.Empty;
    public string? MatchDetails { get; set; }
    public DateTime ScreenedAt { get; set; } = DateTime.UtcNow;
    public Guid? ReviewedBy { get; set; }
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewOutcome { get; set; }
}

public class VelocityCounter : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string CounterKey { get; set; } = string.Empty;
    public DateTime WindowStart { get; set; }
    public int WindowSeconds { get; set; }
    public int CountValue { get; set; }
    public long AmountValue { get; set; }
}
