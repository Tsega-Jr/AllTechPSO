namespace AllTech.Payments.Implementation.Providers.Telebirr;

/// <summary>
/// THE Telebirr status-vocabulary seam (DECISIONS D3): the single place that
/// maps raw Telebirr tradeStatus values onto the adapter-level canonical
/// vocabulary the payment engine consumes ("COMPLETED", "PENDING", "FAILED",
/// "CANCELLED", "EXPIRED", "UNKNOWN").
/// <para>
/// Safety rule: an absent or unrecognised status maps to "UNKNOWN" —
/// <b>never</b> to "COMPLETED". An unclear provider status must not move
/// money (RAD §16, AT-002). When the canonical status model is decided
/// (DECISIONS D3), only this map changes.
/// </para>
/// </summary>
public static class TelebirrStatusMap
{
    /// <summary>Canonical terminal success value the engine already recognizes.</summary>
    public const string Completed = "COMPLETED";

    public const string Pending = "PENDING";
    public const string Failed = "FAILED";
    public const string Cancelled = "CANCELLED";
    public const string Expired = "EXPIRED";
    public const string Unknown = "UNKNOWN";

    /// <summary>Normalizes a raw Telebirr tradeStatus to the canonical vocabulary.</summary>
    public static string Normalize(string? rawStatus)
    {
        var value = (rawStatus ?? string.Empty).Trim().ToUpperInvariant();

        return value switch
        {
            "COMPLETED" or "SUCCESS" or "SUCCESSFUL" or "PAID" or "FINISHED" => Completed,
            "PENDING" or "PROCESSING" or "WAITING" or "WAIT_BUYER_PAY" or "IN_PROGRESS" => Pending,
            "FAILED" or "FAIL" or "DECLINED" or "REJECTED" => Failed,
            "CANCELLED" or "CANCELED" or "BUYER_CANCELLED" => Cancelled,
            "EXPIRED" or "TIMEOUT" or "ORDER_TIMEOUT" => Expired,
            _ => Unknown // unknown/empty — never success
        };
    }

    /// <summary>True only for canonical terminal success — the money-moment predicate.</summary>
    public static bool IsTerminalSuccess(string canonicalStatus) =>
        string.Equals(canonicalStatus, Completed, StringComparison.OrdinalIgnoreCase);
}
