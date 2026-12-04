using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace AllTech.Admin.Implementation.HttpClients;

public sealed record OwnerReadResult<T>(string Status, DateTime AsOf, T? Data)
{
    public static OwnerReadResult<T> Unavailable() => new("unavailable", DateTime.UtcNow, default);
    public static OwnerReadResult<T> Ok(T data) => new("ok", DateTime.UtcNow, data);
}

public interface IPaymentOwnerClient
{
    Task<OwnerReadResult<JsonElement>> GetTransactionMetricsAsync(CancellationToken ct = default);
    Task<OwnerReadResult<JsonElement>> GetProviderMetricsAsync(CancellationToken ct = default);
}

public interface IMerchantOwnerClient
{
    Task<OwnerReadResult<JsonElement>> GetMerchantCountsAsync(CancellationToken ct = default);

    /// <summary>Proposed Merchant route (not yet implemented by the Merchant team).</summary>
    Task<OwnerReadResult<JsonElement>> GetFeeAssignmentsAsync(string queryString, CancellationToken ct = default);

    /// <summary>Proposed Merchant route (not yet implemented by the Merchant team).</summary>
    Task<OwnerReadResult<JsonElement>> GetMerchantFeeAssignmentAsync(Guid merchantId, CancellationToken ct = default);
}

public sealed class PaymentOwnerClient(HttpClient http) : IPaymentOwnerClient
{
    public Task<OwnerReadResult<JsonElement>> GetTransactionMetricsAsync(CancellationToken ct = default)
        => GetAsync("internal/v1/metrics/transactions", ct);

    public Task<OwnerReadResult<JsonElement>> GetProviderMetricsAsync(CancellationToken ct = default)
        => GetAsync("internal/v1/metrics/providers", ct);

    private Task<OwnerReadResult<JsonElement>> GetAsync(string path, CancellationToken ct)
        => OwnerHttp.GetAsync(http, path, ct);
}

public sealed class MerchantOwnerClient(HttpClient http) : IMerchantOwnerClient
{
    public Task<OwnerReadResult<JsonElement>> GetMerchantCountsAsync(CancellationToken ct = default)
        => OwnerHttp.GetAsync(http, "internal/v1/metrics/merchants", ct);

    public Task<OwnerReadResult<JsonElement>> GetFeeAssignmentsAsync(string queryString, CancellationToken ct = default)
        => OwnerHttp.GetAsync(http, "internal/v1/merchants/fee-assignments" + queryString, ct);

    public Task<OwnerReadResult<JsonElement>> GetMerchantFeeAssignmentAsync(Guid merchantId, CancellationToken ct = default)
        => OwnerHttp.GetAsync(http, $"internal/v1/merchants/{merchantId}/fee-assignment", ct);
}

internal static class OwnerHttp
{
    public static async Task<OwnerReadResult<JsonElement>> GetAsync(HttpClient http, string path, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(path, ct);
            if (!response.IsSuccessStatusCode)
                return OwnerReadResult<JsonElement>.Unavailable();

            var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
            return json.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null
                ? OwnerReadResult<JsonElement>.Unavailable()
                : OwnerReadResult<JsonElement>.Ok(json);
        }
        catch (Exception)
        {
            return OwnerReadResult<JsonElement>.Unavailable();
        }
    }
}
