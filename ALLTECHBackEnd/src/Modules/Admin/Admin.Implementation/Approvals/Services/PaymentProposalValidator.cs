using System.Text.Json;
using AllTech.Admin.Implementation.Risk;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Approvals.Services;

/// <summary>
/// Shape checks for proposals that Admin forwards to Payment once approved. Catching a
/// malformed proposal at creation is far cheaper than a dead outbox row after approval.
/// </summary>
public static class PaymentProposalValidator
{
    private static readonly HashSet<string> NeedsTarget = new(StringComparer.OrdinalIgnoreCase)
    {
        "refund.approve", "settlement.approve", "provider.config.live_change",
        "provider.availability.change", "routing.rule.publish",
        "payout.hold", "payout.release", "payout.retry", "payout.status_inquiry",
        "settlement.recalculate", "financial_exception.resolve",
        RiskRuleProposalValidator.UpdateAction, RiskRuleProposalValidator.StatusAction
    };

    public static void Validate(string actionType, Guid? targetEntityId, string? proposalJson)
    {
        if (RiskRuleProposalValidator.IsRiskRuleAction(actionType))
        {
            if (NeedsTarget.Contains(actionType) && (targetEntityId is null || targetEntityId == Guid.Empty))
                Fail($"'{actionType}' needs the id of the Payment risk rule it changes (targetEntityId).");
            RiskRuleProposalValidator.Validate(actionType, proposalJson);
            return;
        }

        var isLedger = actionType.Equals("ledger.adjustment.post", StringComparison.OrdinalIgnoreCase);
        var isAvailability = actionType.Equals("provider.availability.change", StringComparison.OrdinalIgnoreCase);
        if (!isLedger && !NeedsTarget.Contains(actionType)) return;

        if (NeedsTarget.Contains(actionType) && (targetEntityId is null || targetEntityId == Guid.Empty))
            Fail($"'{actionType}' needs the id of the Payment record it acts on (targetEntityId).");

        if (!isLedger && !isAvailability) return;

        var body = Parse(proposalJson);

        if (isAvailability && string.IsNullOrWhiteSpace(Str(body, "status")))
            Fail("A provider availability change needs a 'status' in the proposal.");

        if (isLedger)
        {
            var missing = new List<string>();
            if (!IsGuid(body, "debitAccountId")) missing.Add("debitAccountId");
            if (!IsGuid(body, "creditAccountId")) missing.Add("creditAccountId");
            if (!(Get(body, "amount") is { ValueKind: JsonValueKind.Number } amt && amt.TryGetInt64(out var a) && a > 0))
                missing.Add("amount (positive, minor units)");
            if (string.IsNullOrWhiteSpace(Str(body, "currency"))) missing.Add("currency");
            if (string.IsNullOrWhiteSpace(Str(body, "reason"))) missing.Add("reason");
            if (missing.Count > 0)
                Fail($"A ledger adjustment proposal is missing: {string.Join(", ", missing)}.");
            if (Str(body, "debitAccountId") is { } d && d.Equals(Str(body, "creditAccountId"), StringComparison.OrdinalIgnoreCase))
                Fail("Debit and credit accounts must be different.");
        }
    }

    private static JsonElement Parse(string? json)
    {
        try
        {
            var el = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json).RootElement;
            if (el.ValueKind != JsonValueKind.Object) Fail("The proposal must be a JSON object.");
            return el;
        }
        catch (JsonException)
        {
            Fail("The proposal is not valid JSON.");
            throw; // unreachable
        }
    }

    private static JsonElement? Get(JsonElement body, string name)
    {
        foreach (var p in body.EnumerateObject())
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
                return p.Value;
        return null;
    }

    private static string? Str(JsonElement body, string name) =>
        Get(body, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static bool IsGuid(JsonElement body, string name) =>
        Guid.TryParse(Str(body, name), out var g) && g != Guid.Empty;

    private static void Fail(string message) =>
        throw new DomainException(400, "approval.proposal_invalid", message);
}
