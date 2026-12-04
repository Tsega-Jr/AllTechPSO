using System.Text.Json;
using System.Text.RegularExpressions;
using AllTech.Admin.Infrastructure.Models.Fees;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Fees.Services;

/// <summary>Field and conflict validation for merchant fee rules and provider cost rules.</summary>
public static partial class FeeRuleValidator
{
    public static readonly HashSet<string> TransactionTypes = new(StringComparer.Ordinal) { "payment", "refund", "payout" };
    public static readonly HashSet<string> CalculationTypes = new(StringComparer.Ordinal) { "percentage", "fixed", "percentage_plus_fixed", "tiered" };
    public static readonly HashSet<string> FeeBearers = new(StringComparer.Ordinal) { "merchant", "customer", "split" };
    public static readonly HashSet<string> RuleStatuses = new(StringComparer.Ordinal) { "active", "inactive" };

    [GeneratedRegex("^[a-z0-9_]{2,32}$")]
    private static partial Regex MethodToken();

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyCode();

    /// <summary>Validates one rule's own fields. Throws 400 with every problem listed.</summary>
    public static void Validate(FeeRule r)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(r.Name)) errors.Add("Name is required.");
        if (!TransactionTypes.Contains(r.TransactionType)) errors.Add($"Transaction type must be one of: {string.Join(", ", TransactionTypes)}.");
        if (!FeeBearers.Contains(r.FeeBearer)) errors.Add($"Fee bearer must be one of: {string.Join(", ", FeeBearers)}.");
        if (!RuleStatuses.Contains(r.Status)) errors.Add("Status must be active or inactive.");
        if (!CurrencyCode().IsMatch(r.Currency)) errors.Add("Currency must be a 3-letter ISO code such as ETB.");
        if (r.PaymentMethod is not null && !MethodToken().IsMatch(r.PaymentMethod)) errors.Add("Payment method must be a lowercase code such as card or wallet.");
        if (r.Priority is < 1 or > 1000) errors.Add("Priority must be between 1 and 1000.");
        if (r.EffectiveFromUtc is { } from && r.EffectiveToUtc is { } to && to <= from) errors.Add("Effective end must be after the effective start.");

        ValidateAmounts(r.CalculationType, r.PercentageBps, r.FixedAmountMinor, r.MinFeeMinor, r.MaxFeeMinor, r.Tiers, errors);

        if (errors.Count > 0)
            throw new DomainException(400, "fee_rule.invalid", string.Join(" ", errors));
    }

    public static void Validate(ProviderFeeRule r)
    {
        var errors = new List<string>();
        if (!TransactionTypes.Contains(r.TransactionType)) errors.Add($"Transaction type must be one of: {string.Join(", ", TransactionTypes)}.");
        if (r.PaymentMethod is not null && !MethodToken().IsMatch(r.PaymentMethod)) errors.Add("Payment method must be a lowercase code such as card or wallet.");
        if (r.CalculationType == "tiered") errors.Add("Provider cost rules do not support tiered pricing.");
        ValidateAmounts(r.CalculationType, r.PercentageBps, r.FixedAmountMinor, r.MinFeeMinor, r.MaxFeeMinor, null, errors);

        if (errors.Count > 0)
            throw new DomainException(400, "provider_fee_rule.invalid", string.Join(" ", errors));
    }

    private static void ValidateAmounts(string calc, int? bps, long? fixedMinor, long? min, long? max, string? tiers, List<string> errors)
    {
        if (!CalculationTypes.Contains(calc))
        {
            errors.Add($"Calculation type must be one of: {string.Join(", ", CalculationTypes)}.");
            return;
        }

        if (bps is < 0 or > 10000) errors.Add("Percentage must be between 0 and 10000 basis points (0%–100%).");
        if (fixedMinor is < 0) errors.Add("Fixed amount cannot be negative.");
        if (min is < 0) errors.Add("Minimum fee cannot be negative.");
        if (max is < 0) errors.Add("Maximum fee cannot be negative.");
        if (min is { } mn && max is { } mx && mn > mx) errors.Add("Minimum fee cannot be greater than the maximum fee.");

        switch (calc)
        {
            case "percentage":
                if (bps is null) errors.Add("A percentage rule needs a percentage.");
                if (fixedMinor is not null) errors.Add("A percentage rule cannot have a fixed amount; use percentage_plus_fixed.");
                break;
            case "fixed":
                if (fixedMinor is null) errors.Add("A fixed rule needs a fixed amount.");
                if (bps is not null) errors.Add("A fixed rule cannot have a percentage; use percentage_plus_fixed.");
                break;
            case "percentage_plus_fixed":
                if (bps is null || fixedMinor is null) errors.Add("A percentage_plus_fixed rule needs both a percentage and a fixed amount.");
                break;
            case "tiered":
                ValidateTiers(tiers, errors);
                break;
        }
    }

    private static void ValidateTiers(string? tiers, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(tiers))
        {
            errors.Add("A tiered rule needs a tiers list.");
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(tiers);
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() == 0)
            {
                errors.Add("Tiers must be a non-empty JSON array.");
                return;
            }

            long? previous = null;
            var count = doc.RootElement.GetArrayLength();
            var index = 0;
            foreach (var tier in doc.RootElement.EnumerateArray())
            {
                index++;
                if (!tier.TryGetProperty("percentageBps", out var b) || b.ValueKind != JsonValueKind.Number ||
                    b.GetInt32() is < 0 or > 10000)
                    errors.Add($"Tier {index} needs percentageBps between 0 and 10000.");

                var hasUpTo = tier.TryGetProperty("upToMinor", out var u) && u.ValueKind == JsonValueKind.Number;
                if (!hasUpTo)
                {
                    if (index != count) errors.Add($"Only the last tier may be open-ended (tier {index}).");
                    continue;
                }

                var upTo = u.GetInt64();
                if (previous is { } p && upTo <= p) errors.Add($"Tier {index} must start above the previous tier.");
                previous = upTo;
            }
        }
        catch (JsonException)
        {
            errors.Add("Tiers must be valid JSON.");
        }
    }

    /// <summary>
    /// Two active rules conflict when they match the same transactions (type, method, provider,
    /// currency) at the same priority during overlapping effective windows.
    /// </summary>
    public static void EnsureNoConflicts(IReadOnlyCollection<FeeRule> rules)
    {
        var active = rules.Where(r => r.Status == "active").ToList();
        var conflicts = new List<string>();

        for (var i = 0; i < active.Count; i++)
        for (var j = i + 1; j < active.Count; j++)
        {
            var a = active[i];
            var b = active[j];
            if (Key(a) != Key(b)) continue;
            if (!Overlaps(a.EffectiveFromUtc, a.EffectiveToUtc, b.EffectiveFromUtc, b.EffectiveToUtc)) continue;
            conflicts.Add($"'{a.Name}' and '{b.Name}'");
        }

        if (conflicts.Count > 0)
            throw new DomainException(409, "fee_rule.conflict",
                $"These rules apply to the same transactions at the same priority: {string.Join("; ", conflicts)}. " +
                "Change the priority, scope or effective dates.");
    }

    public static string Key(FeeRule r) =>
        $"{r.TransactionType}|{r.PaymentMethod ?? "*"}|{r.ProviderCode ?? "*"}|{r.Currency}|{r.Priority}";

    private static bool Overlaps(DateTime? aFrom, DateTime? aTo, DateTime? bFrom, DateTime? bTo)
    {
        var aStart = aFrom ?? DateTime.MinValue;
        var aEnd = aTo ?? DateTime.MaxValue;
        var bStart = bFrom ?? DateTime.MinValue;
        var bEnd = bTo ?? DateTime.MaxValue;
        return aStart < bEnd && bStart < aEnd;
    }
}
