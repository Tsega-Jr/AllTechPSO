using System.Text.Json;

namespace AllTech.Payments.Implementation.Services;

/// <summary>
/// Reads and writes the sandbox (test-key) mode stored on a payment intent.
/// The mode is decided once, when the intent is created, and is then read from
/// the intent everywhere: browser payment calls, provider callbacks and webhooks
/// carry no test key, so the request environment cannot be trusted for them.
/// </summary>
public static class IntentSandboxMode
{
    public const string MetadataKey = "Sandbox";

    public static bool IsSandbox(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson) || metadataJson == "{}")
            return false;
        try
        {
            var metaDict = JsonSerializer.Deserialize<Dictionary<string, string>>(metadataJson);
            return metaDict is not null
                && metaDict.TryGetValue(MetadataKey, out var value)
                && string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    public static void Mark(IDictionary<string, string> metadata)
    {
        metadata[MetadataKey] = "true";
    }
}
