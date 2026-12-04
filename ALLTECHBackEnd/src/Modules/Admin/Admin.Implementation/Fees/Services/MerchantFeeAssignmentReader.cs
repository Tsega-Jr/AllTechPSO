using System.Text;
using System.Text.Json;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Fees.Services;

/// <summary>
/// Merchant fee assignments are owned by Merchant.Api (Merchant DB). Admin only reads them;
/// assigning a plan to a merchant needs no Admin approval. When Merchant's route is missing
/// or down, every read fails with 503 owner.unavailable rather than inventing data.
/// </summary>
public interface IMerchantFeeAssignmentReader
{
    Task<JsonElement> ListAsync(Guid? merchantId, Guid? feePlanId, Guid? feePlanVersionId, string? status, int page, int pageSize, CancellationToken ct);
    Task<JsonElement> GetForMerchantAsync(Guid merchantId, CancellationToken ct);
    Task<int> CountActiveForVersionAsync(Guid feePlanVersionId, CancellationToken ct);
}

public class MerchantFeeAssignmentReader(IMerchantOwnerClient merchant) : IMerchantFeeAssignmentReader
{
    public async Task<JsonElement> ListAsync(
        Guid? merchantId, Guid? feePlanId, Guid? feePlanVersionId, string? status, int page, int pageSize, CancellationToken ct)
    {
        var qs = new StringBuilder($"?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 200)}");
        if (merchantId is { } m) qs.Append("&merchantId=").Append(m);
        if (feePlanId is { } p) qs.Append("&feePlanId=").Append(p);
        if (feePlanVersionId is { } v) qs.Append("&feePlanVersionId=").Append(v);
        if (!string.IsNullOrWhiteSpace(status)) qs.Append("&status=").Append(Uri.EscapeDataString(status));

        var result = await merchant.GetFeeAssignmentsAsync(qs.ToString(), ct);
        return Unwrap(result);
    }

    public async Task<JsonElement> GetForMerchantAsync(Guid merchantId, CancellationToken ct)
        => Unwrap(await merchant.GetMerchantFeeAssignmentAsync(merchantId, ct));

    public async Task<int> CountActiveForVersionAsync(Guid feePlanVersionId, CancellationToken ct)
    {
        var data = await ListAsync(null, null, feePlanVersionId, "active", 1, 1, ct);
        if (data.ValueKind == JsonValueKind.Object &&
            data.TryGetProperty("totalCount", out var total) && total.TryGetInt32(out var n))
            return n;
        if (data.ValueKind == JsonValueKind.Array)
            return data.GetArrayLength();

        throw Unavailable();
    }

    /// <summary>Accepts either a bare payload or the standard { success, data } envelope.</summary>
    private static JsonElement Unwrap(OwnerReadResult<JsonElement> result)
    {
        if (result.Status != "ok") throw Unavailable();
        var json = result.Data;
        if (json.ValueKind == JsonValueKind.Object && json.TryGetProperty("data", out var inner) &&
            inner.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
            return inner.Clone();
        return json.Clone();
    }

    private static DomainException Unavailable() => new(503, "owner.unavailable",
        "Merchant fee assignments are owned by Merchant.Api, which does not provide this data yet.");
}
