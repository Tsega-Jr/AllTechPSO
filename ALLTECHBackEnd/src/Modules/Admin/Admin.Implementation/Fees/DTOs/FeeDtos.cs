using System.ComponentModel.DataAnnotations;

namespace AllTech.Admin.Implementation.Fees.DTOs;

// ── Plans ───────────────────────────────────────────────────────────────────

public record FeePlanListItemDto(
    Guid Id,
    string PlanCode,
    string Name,
    string? Description,
    string Status,
    IReadOnlyList<string> SupportedCurrencies,
    int? LatestVersionNumber,
    string? LatestVersionStatus,
    IReadOnlyList<int> ActiveVersionNumbers,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc
);

public record FeePlanDto(
    Guid Id,
    string PlanCode,
    string Name,
    string? Description,
    IReadOnlyList<string> SupportedCurrencies,
    IReadOnlyList<string> MerchantCategories,
    string? InternalNotes,
    string Status,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    IReadOnlyList<FeePlanVersionSummaryDto> Versions
);

public record CreateFeePlanRequest(
    [Required, RegularExpression("^[A-Za-z0-9_]{3,64}$", ErrorMessage = "Plan code must be 3-64 letters, digits or underscores.")]
    string PlanCode,
    [Required, MaxLength(150)] string Name,
    [MaxLength(1000)] string? Description,
    List<string>? SupportedCurrencies,
    List<string>? MerchantCategories,
    [MaxLength(2000)] string? InternalNotes
);

public record UpdateFeePlanRequest(
    [Required, MaxLength(150)] string Name,
    [MaxLength(1000)] string? Description,
    List<string>? SupportedCurrencies,
    List<string>? MerchantCategories,
    [MaxLength(2000)] string? InternalNotes
);

public record FeeReasonRequest([Required, MinLength(5), MaxLength(1000)] string Reason);

// ── Versions ────────────────────────────────────────────────────────────────

public record FeePlanVersionSummaryDto(
    Guid Id,
    Guid FeePlanId,
    int VersionNumber,
    string Status,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    string? ChangeSummary,
    int RuleCount,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    Guid? SubmittedBy,
    DateTime? SubmittedAtUtc,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId,
    int RowVersion
);

public record FeePlanVersionDto(
    Guid Id,
    Guid FeePlanId,
    string PlanCode,
    string PlanName,
    int VersionNumber,
    Guid? BasedOnVersionId,
    string Status,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    string? ChangeSummary,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    Guid? SubmittedBy,
    DateTime? SubmittedAtUtc,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId,
    int RowVersion,
    IReadOnlyList<FeeRuleDto> Rules
);

public record FeeVersionHistoryItemDto(
    Guid Id,
    Guid FeePlanId,
    string PlanCode,
    string PlanName,
    int VersionNumber,
    string Status,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    int RuleCount,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId
);

public record PagedFeeVersions(
    IReadOnlyList<FeeVersionHistoryItemDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

public record FeeVersionHistoryFilter(
    Guid? FeePlanId = null,
    string? Status = null,
    Guid? CreatedBy = null,
    Guid? ApprovedBy = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 20
);

public record CreateFeePlanVersionRequest(
    Guid? BasedOnVersionId,
    [MaxLength(1000)] string? ChangeSummary
);

public record UpdateFeePlanVersionRequest(
    [MaxLength(1000)] string? ChangeSummary,
    DateTime? EffectiveFromUtc,
    int RowVersion
);

public record SubmitFeeVersionRequest(
    [Required, MinLength(5), MaxLength(1000)] string Reason,
    DateTime? EffectiveFromUtc,
    int RowVersion
);

public record FeeRuleDiffDto(
    string Key,
    string Name,
    /// <summary>added | removed | changed | unchanged</summary>
    string Change,
    FeeRuleDto? From,
    FeeRuleDto? To,
    IReadOnlyList<string> ChangedFields
);

public record FeeVersionComparisonDto(
    Guid FromVersionId,
    int FromVersionNumber,
    Guid ToVersionId,
    int ToVersionNumber,
    IReadOnlyList<FeeRuleDiffDto> Rules
);

// ── Rules ───────────────────────────────────────────────────────────────────

public record FeeRuleDto(
    Guid Id,
    string Name,
    string TransactionType,
    string? PaymentMethod,
    string? ProviderCode,
    string Currency,
    string CalculationType,
    int? PercentageBps,
    long? FixedAmountMinor,
    long? MinFeeMinor,
    long? MaxFeeMinor,
    string? Tiers,
    string FeeBearer,
    int Priority,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    string Status
);

public record UpsertFeeRuleRequest(
    [Required, MaxLength(150)] string Name,
    [Required] string TransactionType,
    string? PaymentMethod,
    [MaxLength(64)] string? ProviderCode,
    [Required, StringLength(3, MinimumLength = 3)] string Currency,
    [Required] string CalculationType,
    int? PercentageBps,
    long? FixedAmountMinor,
    long? MinFeeMinor,
    long? MaxFeeMinor,
    string? Tiers,
    string? FeeBearer,
    int? Priority,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    string? Status
);

// ── Merchant overrides ──────────────────────────────────────────────────────

public record MerchantFeeOverrideDto(
    Guid Id,
    Guid MerchantId,
    string? MerchantName,
    Guid FeeRuleId,
    string RuleName,
    string PlanCode,
    int VersionNumber,
    int? OriginalPercentageBps,
    long? OriginalFixedAmountMinor,
    int? OverridePercentageBps,
    long? OverrideFixedAmountMinor,
    long? OverrideMinFeeMinor,
    long? OverrideMaxFeeMinor,
    string Reason,
    DateTime EffectiveFromUtc,
    DateTime? ExpiresAtUtc,
    string Status,
    Guid RequestedBy,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId,
    DateTime CreatedAtUtc
);

public record CreateMerchantFeeOverrideRequest(
    [Required] Guid MerchantId,
    [MaxLength(200)] string? MerchantName,
    [Required] Guid FeeRuleId,
    [Range(0, 10000)] int? OverridePercentageBps,
    [Range(0, long.MaxValue)] long? OverrideFixedAmountMinor,
    [Range(0, long.MaxValue)] long? OverrideMinFeeMinor,
    [Range(0, long.MaxValue)] long? OverrideMaxFeeMinor,
    [Required, MinLength(5), MaxLength(1000)] string Reason,
    DateTime? EffectiveFromUtc,
    DateTime? ExpiresAtUtc
);

// ── Provider costs ──────────────────────────────────────────────────────────

public record ProviderFeeRuleDto(
    Guid Id,
    string? PaymentMethod,
    string TransactionType,
    string CalculationType,
    int? PercentageBps,
    long? FixedAmountMinor,
    long? MinFeeMinor,
    long? MaxFeeMinor
);

public record ProviderFeeScheduleDto(
    Guid Id,
    string ProviderCode,
    string Name,
    string Currency,
    int VersionNumber,
    Guid? BasedOnScheduleId,
    string Status,
    DateTime? EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    string? Notes,
    Guid CreatedBy,
    DateTime CreatedAtUtc,
    Guid? SubmittedBy,
    DateTime? SubmittedAtUtc,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId,
    int RowVersion,
    IReadOnlyList<ProviderFeeRuleDto> Rules
);

public record CreateProviderFeeScheduleRequest(
    [Required, RegularExpression("^[A-Za-z0-9_\\-]{2,64}$")] string ProviderCode,
    [Required, MaxLength(150)] string Name,
    [Required, StringLength(3, MinimumLength = 3)] string Currency,
    [MaxLength(2000)] string? Notes
);

public record UpsertProviderFeeRuleRequest(
    string? PaymentMethod,
    [Required] string TransactionType,
    [Required] string CalculationType,
    int? PercentageBps,
    long? FixedAmountMinor,
    long? MinFeeMinor,
    long? MaxFeeMinor
);
