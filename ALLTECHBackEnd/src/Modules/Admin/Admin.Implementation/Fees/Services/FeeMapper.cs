using System.Text.Json;
using AllTech.Admin.Implementation.Fees.DTOs;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Implementation.Fees.Services;

internal static class FeeMapper
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static FeeRuleDto ToDto(FeeRule r) => new(
        r.Id, r.Name, r.TransactionType, r.PaymentMethod, r.ProviderCode, r.Currency, r.CalculationType,
        r.PercentageBps, r.FixedAmountMinor, r.MinFeeMinor, r.MaxFeeMinor, r.Tiers, r.FeeBearer, r.Priority,
        r.EffectiveFromUtc, r.EffectiveToUtc, r.Status);

    public static FeePlanVersionSummaryDto ToSummary(FeePlanVersion v) => new(
        v.Id, v.FeePlanId, v.VersionNumber, v.Status, v.EffectiveFromUtc, v.EffectiveToUtc, v.ChangeSummary,
        v.Rules.Count, v.CreatedBy, v.CreatedAtUtc, v.SubmittedBy, v.SubmittedAtUtc, v.ApprovedBy, v.ApprovedAtUtc,
        v.ApprovalRequestId, v.RowVersion);

    public static FeePlanVersionDto ToDto(FeePlanVersion v) => new(
        v.Id, v.FeePlanId, v.FeePlan.PlanCode, v.FeePlan.Name, v.VersionNumber, v.BasedOnVersionId, v.Status,
        v.EffectiveFromUtc, v.EffectiveToUtc, v.ChangeSummary, v.CreatedBy, v.CreatedAtUtc, v.SubmittedBy,
        v.SubmittedAtUtc, v.ApprovedBy, v.ApprovedAtUtc, v.ApprovalRequestId, v.RowVersion,
        v.Rules.OrderBy(r => r.Priority).ThenBy(r => r.Name).Select(ToDto).ToList());

    public static FeePlanDto ToDto(FeePlan p) => new(
        p.Id, p.PlanCode, p.Name, p.Description, p.SupportedCurrencies, p.MerchantCategories, p.InternalNotes,
        p.Status, p.CreatedBy, p.CreatedAtUtc, p.UpdatedAtUtc,
        p.Versions.OrderByDescending(v => v.VersionNumber).Select(ToSummary).ToList());

    public static ProviderFeeRuleDto ToDto(ProviderFeeRule r) => new(
        r.Id, r.PaymentMethod, r.TransactionType, r.CalculationType, r.PercentageBps, r.FixedAmountMinor,
        r.MinFeeMinor, r.MaxFeeMinor);

    public static ProviderFeeScheduleDto ToDto(ProviderFeeSchedule s) => new(
        s.Id, s.ProviderCode, s.Name, s.Currency, s.VersionNumber, s.BasedOnScheduleId, s.Status,
        s.EffectiveFromUtc, s.EffectiveToUtc, s.Notes, s.CreatedBy, s.CreatedAtUtc, s.SubmittedBy,
        s.SubmittedAtUtc, s.ApprovedBy, s.ApprovedAtUtc, s.ApprovalRequestId, s.RowVersion,
        s.Rules.Select(ToDto).ToList());

    /// <summary>Stable, comparable projection of a rule used in snapshots and approval diffs.</summary>
    public static object RuleSnapshot(FeeRule r) => new
    {
        r.Name, r.TransactionType, r.PaymentMethod, r.ProviderCode, r.Currency, r.CalculationType,
        r.PercentageBps, r.FixedAmountMinor, r.MinFeeMinor, r.MaxFeeMinor, r.Tiers, r.FeeBearer,
        r.Priority, r.EffectiveFromUtc, r.EffectiveToUtc, r.Status
    };

    public static string SnapshotRules(IEnumerable<FeeRule> rules) =>
        JsonSerializer.Serialize(rules.OrderBy(r => r.Priority).ThenBy(r => r.Name).Select(RuleSnapshot), Json);

    public static FeeRule CopyRule(FeeRule r) => new()
    {
        Name = r.Name, TransactionType = r.TransactionType, PaymentMethod = r.PaymentMethod,
        ProviderCode = r.ProviderCode, Currency = r.Currency, CalculationType = r.CalculationType,
        PercentageBps = r.PercentageBps, FixedAmountMinor = r.FixedAmountMinor, MinFeeMinor = r.MinFeeMinor,
        MaxFeeMinor = r.MaxFeeMinor, Tiers = r.Tiers, FeeBearer = r.FeeBearer, Priority = r.Priority,
        EffectiveFromUtc = r.EffectiveFromUtc, EffectiveToUtc = r.EffectiveToUtc, Status = r.Status
    };

    public static void Apply(FeeRule r, UpsertFeeRuleRequest req)
    {
        r.Name = req.Name.Trim();
        r.TransactionType = req.TransactionType.Trim().ToLowerInvariant();
        r.PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? null : req.PaymentMethod.Trim().ToLowerInvariant();
        r.ProviderCode = string.IsNullOrWhiteSpace(req.ProviderCode) ? null : req.ProviderCode.Trim();
        r.Currency = req.Currency.Trim().ToUpperInvariant();
        r.CalculationType = req.CalculationType.Trim().ToLowerInvariant();
        r.PercentageBps = req.PercentageBps;
        r.FixedAmountMinor = req.FixedAmountMinor;
        r.MinFeeMinor = req.MinFeeMinor;
        r.MaxFeeMinor = req.MaxFeeMinor;
        r.Tiers = string.IsNullOrWhiteSpace(req.Tiers) ? null : req.Tiers.Trim();
        r.FeeBearer = string.IsNullOrWhiteSpace(req.FeeBearer) ? "merchant" : req.FeeBearer.Trim().ToLowerInvariant();
        r.Priority = req.Priority ?? 100;
        r.EffectiveFromUtc = req.EffectiveFromUtc;
        r.EffectiveToUtc = req.EffectiveToUtc;
        r.Status = string.IsNullOrWhiteSpace(req.Status) ? "active" : req.Status.Trim().ToLowerInvariant();
    }

    public static void Apply(ProviderFeeRule r, UpsertProviderFeeRuleRequest req)
    {
        r.PaymentMethod = string.IsNullOrWhiteSpace(req.PaymentMethod) ? null : req.PaymentMethod.Trim().ToLowerInvariant();
        r.TransactionType = req.TransactionType.Trim().ToLowerInvariant();
        r.CalculationType = req.CalculationType.Trim().ToLowerInvariant();
        r.PercentageBps = req.PercentageBps;
        r.FixedAmountMinor = req.FixedAmountMinor;
        r.MinFeeMinor = req.MinFeeMinor;
        r.MaxFeeMinor = req.MaxFeeMinor;
    }

    public static List<string> NormalizeCodes(IEnumerable<string>? values, bool upper) =>
        (values ?? [])
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Select(v => upper ? v.Trim().ToUpperInvariant() : v.Trim().ToLowerInvariant())
            .Distinct()
            .ToList();
}
