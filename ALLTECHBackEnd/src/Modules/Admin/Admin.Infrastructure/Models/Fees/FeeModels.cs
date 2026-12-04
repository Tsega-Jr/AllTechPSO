using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models.Fees;

/// <summary>
/// Pricing package identity. Pricing itself lives in <see cref="FeePlanVersion"/> rows.
/// Status: draft | active | suspended | archived
/// </summary>
public class FeePlan : BaseEntity
{
    public string PlanCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string> SupportedCurrencies { get; set; } = new();
    public List<string> MerchantCategories { get; set; } = new();
    public string? InternalNotes { get; set; }
    public string Status { get; set; } = FeeStatuses.Draft;
    public Guid CreatedBy { get; set; }
    public Guid? UpdatedBy { get; set; }

    public ICollection<FeePlanVersion> Versions { get; set; } = new List<FeePlanVersion>();
}

/// <summary>
/// Immutable-once-submitted pricing version of a plan.
/// Status: draft → pending_approval → scheduled | active → retired; pending_approval → draft (rejected / changes requested)
/// </summary>
public class FeePlanVersion : BaseEntity
{
    public Guid FeePlanId { get; set; }
    public FeePlan FeePlan { get; set; } = null!;

    public int VersionNumber { get; set; }
    public Guid? BasedOnVersionId { get; set; }
    public string Status { get; set; } = FeeStatuses.Draft;
    public DateTime? EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    public string? ChangeSummary { get; set; }

    /// <summary>JSON snapshot of the rules frozen at submission time.</summary>
    public string? Snapshot { get; set; }

    public Guid CreatedBy { get; set; }
    public Guid? SubmittedBy { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public Guid? ApprovalRequestId { get; set; }

    /// <summary>Optimistic concurrency token.</summary>
    public int RowVersion { get; set; }

    public ICollection<FeeRule> Rules { get; set; } = new List<FeeRule>();
}

/// <summary>
/// A single merchant-facing pricing rule inside a plan version.
/// Amounts are minor units (1 ETB = 100); rates are basis points (1% = 100 bps).
/// </summary>
public class FeeRule : BaseEntity
{
    public Guid FeePlanVersionId { get; set; }
    public FeePlanVersion FeePlanVersion { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    /// <summary>payment | refund | payout</summary>
    public string TransactionType { get; set; } = "payment";
    /// <summary>card | wallet | bank | null (any)</summary>
    public string? PaymentMethod { get; set; }
    public string? ProviderCode { get; set; }
    public string Currency { get; set; } = "ETB";
    /// <summary>percentage | fixed | percentage_plus_fixed | tiered</summary>
    public string CalculationType { get; set; } = "percentage";
    public int? PercentageBps { get; set; }
    public long? FixedAmountMinor { get; set; }
    public long? MinFeeMinor { get; set; }
    public long? MaxFeeMinor { get; set; }
    /// <summary>JSON array of tiers for calculation_type = tiered.</summary>
    public string? Tiers { get; set; }
    /// <summary>merchant | customer | split</summary>
    public string FeeBearer { get; set; } = "merchant";
    public int Priority { get; set; } = 100;
    public DateTime? EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    /// <summary>active | inactive</summary>
    public string Status { get; set; } = "active";
}

/// <summary>
/// Negotiated exception to a single fee rule for one merchant.
/// Status: pending_approval → active → expired | revoked; pending_approval → rejected
/// </summary>
public class MerchantFeeOverride : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string? MerchantNameSnapshot { get; set; }

    public Guid FeeRuleId { get; set; }
    public FeeRule FeeRule { get; set; } = null!;

    public int? OriginalPercentageBps { get; set; }
    public long? OriginalFixedAmountMinor { get; set; }
    public int? OverridePercentageBps { get; set; }
    public long? OverrideFixedAmountMinor { get; set; }
    public long? OverrideMinFeeMinor { get; set; }
    public long? OverrideMaxFeeMinor { get; set; }

    public string Reason { get; set; } = string.Empty;
    public DateTime EffectiveFromUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAtUtc { get; set; }
    public string Status { get; set; } = FeeStatuses.PendingApproval;

    public Guid RequestedBy { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public Guid? ApprovalRequestId { get; set; }
    public Guid? RevokedBy { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}

/// <summary>
/// Versioned cost agreement between AllTech and a payment provider. Not merchant-facing.
/// Status: same lifecycle as <see cref="FeePlanVersion"/>.
/// </summary>
public class ProviderFeeSchedule : BaseEntity
{
    public string ProviderCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Currency { get; set; } = "ETB";
    public int VersionNumber { get; set; }
    public Guid? BasedOnScheduleId { get; set; }
    public string Status { get; set; } = FeeStatuses.Draft;
    public DateTime? EffectiveFromUtc { get; set; }
    public DateTime? EffectiveToUtc { get; set; }
    public string? Notes { get; set; }

    public Guid CreatedBy { get; set; }
    public Guid? SubmittedBy { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    public Guid? ApprovalRequestId { get; set; }

    public int RowVersion { get; set; }

    public ICollection<ProviderFeeRule> Rules { get; set; } = new List<ProviderFeeRule>();
}

public class ProviderFeeRule : BaseEntity
{
    public Guid ScheduleId { get; set; }
    public ProviderFeeSchedule Schedule { get; set; } = null!;

    public string? PaymentMethod { get; set; }
    public string TransactionType { get; set; } = "payment";
    public string CalculationType { get; set; } = "percentage";
    public int? PercentageBps { get; set; }
    public long? FixedAmountMinor { get; set; }
    public long? MinFeeMinor { get; set; }
    public long? MaxFeeMinor { get; set; }
}

public static class FeeStatuses
{
    public const string Draft = "draft";
    public const string PendingApproval = "pending_approval";
    public const string Scheduled = "scheduled";
    public const string Active = "active";
    public const string Retired = "retired";
    public const string Rejected = "rejected";
    public const string Suspended = "suspended";
    public const string Archived = "archived";
    public const string Expired = "expired";
    public const string Revoked = "revoked";
}
