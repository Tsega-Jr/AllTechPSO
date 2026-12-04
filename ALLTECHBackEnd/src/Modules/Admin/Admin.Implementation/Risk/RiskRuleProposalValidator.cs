using System.Net;
using System.Text.Json;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Risk;

/// <summary>
/// Shape checks for risk-rule proposals Admin forwards to Payment once approved. Payment owns
/// and enforces the rules; this is the contract Admin sends to <c>/internal/v1/risk/rules</c>.
/// <para>Create/update body: <c>{ name, description?, ruleType, action, priority, merchantId?, conditions }</c>.</para>
/// <para>Status body: <c>{ status: "active" | "disabled" }</c>.</para>
/// </summary>
public static class RiskRuleProposalValidator
{
    public const string CreateAction = "risk.rule.create";
    public const string UpdateAction = "risk.rule.update";
    public const string StatusAction = "risk.rule.status_change";
    public const string ActionPrefix = "risk.rule.";

    public static readonly IReadOnlyList<string> RuleTypes = ["amount_limit", "velocity", "blocklist"];
    /// <summary>approve and step_up are left out until Payment's engine acts on them.</summary>
    public static readonly IReadOnlyList<string> Actions = ["decline", "review"];
    public static readonly IReadOnlyList<string> Statuses = ["active", "disabled"];
    private static readonly string[] VelocitySubjects = ["ip", "phone", "email", "merchant"];
    private static readonly string[] BlocklistSubjects = ["ip", "phone", "email"];

    public const int MaxNameLength = 128;
    public const int MaxDescriptionLength = 500;
    public const int MinPriority = 1;
    public const int MaxPriority = 1000;
    public const int MinWindowSeconds = 60;
    public const int MaxWindowSeconds = 86_400;
    public const int MaxAttemptsLimit = 100_000;
    public const int MaxBlocklistValues = 500;
    public const int MaxBlocklistValueLength = 256;

    public static bool IsRiskRuleAction(string actionType) =>
        actionType.StartsWith(ActionPrefix, StringComparison.OrdinalIgnoreCase);

    public static void Validate(string actionType, string? proposalJson)
    {
        var body = Parse(proposalJson);

        if (actionType.Equals(StatusAction, StringComparison.OrdinalIgnoreCase))
        {
            if (!OneOf(Str(body, "status"), Statuses))
                Fail("A risk rule status change needs a 'status' of 'active' or 'disabled'.");
            return;
        }

        if (!actionType.Equals(CreateAction, StringComparison.OrdinalIgnoreCase) &&
            !actionType.Equals(UpdateAction, StringComparison.OrdinalIgnoreCase))
            Fail($"'{actionType}' is not a known risk rule action.");

        var errors = new List<string>();

        var name = Str(body, "name")?.Trim();
        if (string.IsNullOrEmpty(name)) errors.Add("name is required");
        else if (name.Length > MaxNameLength) errors.Add($"name must be at most {MaxNameLength} characters");

        if (Get(body, "description") is { } desc && desc.ValueKind is not (JsonValueKind.Null or JsonValueKind.String))
            errors.Add("description must be text");
        else if (Str(body, "description") is { Length: > MaxDescriptionLength })
            errors.Add($"description must be at most {MaxDescriptionLength} characters");

        var ruleType = Str(body, "ruleType");
        if (!OneOf(ruleType, RuleTypes)) errors.Add($"ruleType must be one of {string.Join(", ", RuleTypes)}");

        if (!OneOf(Str(body, "action"), Actions)) errors.Add($"action must be one of {string.Join(", ", Actions)}");

        if (!(Get(body, "priority") is { ValueKind: JsonValueKind.Number } p && p.TryGetInt32(out var priority) &&
              priority is >= MinPriority and <= MaxPriority))
            errors.Add($"priority must be a whole number from {MinPriority} to {MaxPriority}");

        if (Get(body, "merchantId") is { } m && m.ValueKind != JsonValueKind.Null &&
            !(m.ValueKind == JsonValueKind.String && Guid.TryParse(m.GetString(), out var mid) && mid != Guid.Empty))
            errors.Add("merchantId must be a merchant id or null for a platform-wide rule");

        if (Get(body, "conditions") is not { ValueKind: JsonValueKind.Object } conditions)
            errors.Add("conditions must be an object");
        else if (OneOf(ruleType, RuleTypes))
            ValidateConditions(ruleType!.ToLowerInvariant(), conditions, errors);

        if (errors.Count > 0)
            Fail($"The risk rule proposal is invalid: {string.Join("; ", errors)}.");
    }

    private static void ValidateConditions(string ruleType, JsonElement c, List<string> errors)
    {
        switch (ruleType)
        {
            case "amount_limit":
                if (!PositiveLong(c, "maxAmount")) errors.Add("conditions.maxAmount must be a positive amount in minor units");
                if (!(Str(c, "currency") is { Length: 3 } cur && cur.All(char.IsLetter)))
                    errors.Add("conditions.currency must be a 3-letter currency code");
                break;

            case "velocity":
                if (!OneOf(Str(c, "subject"), VelocitySubjects))
                    errors.Add($"conditions.subject must be one of {string.Join(", ", VelocitySubjects)}");
                if (!(Get(c, "maxAttempts") is { ValueKind: JsonValueKind.Number } a && a.TryGetInt32(out var attempts) &&
                      attempts is > 0 and <= MaxAttemptsLimit))
                    errors.Add($"conditions.maxAttempts must be from 1 to {MaxAttemptsLimit}");
                if (!(Get(c, "windowSeconds") is { ValueKind: JsonValueKind.Number } w && w.TryGetInt32(out var window) &&
                      window is >= MinWindowSeconds and <= MaxWindowSeconds))
                    errors.Add($"conditions.windowSeconds must be from {MinWindowSeconds} to {MaxWindowSeconds}");
                if (Get(c, "maxAmount") is { } ma && ma.ValueKind != JsonValueKind.Null && !PositiveLong(c, "maxAmount"))
                    errors.Add("conditions.maxAmount must be a positive amount in minor units when set");
                break;

            case "blocklist":
                var subject = Str(c, "subject");
                if (!OneOf(subject, BlocklistSubjects))
                    errors.Add($"conditions.subject must be one of {string.Join(", ", BlocklistSubjects)}");
                if (Get(c, "values") is not { ValueKind: JsonValueKind.Array } values)
                {
                    errors.Add("conditions.values must be a list");
                    break;
                }
                var items = values.EnumerateArray().ToList();
                if (items.Count is 0 or > MaxBlocklistValues)
                    errors.Add($"conditions.values must hold 1 to {MaxBlocklistValues} entries");
                if (items.Any(v => v.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(v.GetString()) ||
                                   v.GetString()!.Length > MaxBlocklistValueLength))
                    errors.Add($"conditions.values entries must be non-empty text of at most {MaxBlocklistValueLength} characters");
                else if (string.Equals(subject, "ip", StringComparison.OrdinalIgnoreCase) &&
                         items.Any(v => !IPAddress.TryParse(v.GetString()!.Trim(), out _)))
                    errors.Add("conditions.values must all be valid IP addresses");
                break;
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

    private static bool PositiveLong(JsonElement body, string name) =>
        Get(body, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt64(out var n) && n > 0;

    private static bool OneOf(string? value, IEnumerable<string> allowed) =>
        value is not null && allowed.Contains(value, StringComparer.OrdinalIgnoreCase);

    private static void Fail(string message) =>
        throw new DomainException(400, "approval.proposal_invalid", message);
}
