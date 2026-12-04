using System.Text.Json;
using System.Text.Json.Nodes;

namespace AllTech.Admin.Implementation.Approvals.Services;

/// <summary>
/// Shapes the body Admin sends to an owner module for an approved action.
/// Payment reads <c>idempotencyKey</c> and <c>approvalReference</c> from the request body,
/// so they are always set from the approval rather than trusted from the proposal.
/// </summary>
public static class OwnerPayload
{
    private static readonly string[] ReservedKeys =
        ["idempotencyKey", "idempotency_key", "approvalReference", "approval_reference"];

    public static string WithIdempotency(string? payloadJson, string idempotencyKey, Guid approvalId)
    {
        JsonObject body;
        try
        {
            body = string.IsNullOrWhiteSpace(payloadJson)
                ? new JsonObject()
                : JsonNode.Parse(payloadJson) as JsonObject ?? new JsonObject();
        }
        catch (JsonException)
        {
            body = new JsonObject();
        }

        foreach (var key in body.Select(p => p.Key).ToList())
        {
            if (ReservedKeys.Any(r => string.Equals(r, key, StringComparison.OrdinalIgnoreCase)))
                body.Remove(key);
        }

        body["idempotencyKey"]    = idempotencyKey;
        body["approvalReference"] = approvalId.ToString();
        return body.ToJsonString();
    }
}
