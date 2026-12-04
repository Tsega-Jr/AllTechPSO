using System.Text.Json;
using AllTech.Admin.Implementation.HttpClients;

namespace AllTech.Admin.Implementation.OwnerMetrics;

/// <summary>
/// Dashboard metrics read from the owning modules. Any owner failure (missing endpoint,
/// timeout, bad payload) becomes <see cref="OwnerReadResult{T}.Unavailable"/>, never fake data.
/// </summary>
public interface IOwnerMetricsService
{
    Task<OwnerReadResult<TransactionMetricsDto>> GetTransactionMetricsAsync(CancellationToken ct = default);
    Task<OwnerReadResult<ProviderMetricsDto>> GetProviderMetricsAsync(CancellationToken ct = default);
    Task<OwnerReadResult<MerchantCountsDto>> GetMerchantCountsAsync(CancellationToken ct = default);
}

public sealed class LiveOwnerMetricsService(IPaymentOwnerClient payment, IMerchantOwnerClient merchant) : IOwnerMetricsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<OwnerReadResult<TransactionMetricsDto>> GetTransactionMetricsAsync(CancellationToken ct = default)
        => Map<TransactionMetricsDto>(await payment.GetTransactionMetricsAsync(ct));

    public async Task<OwnerReadResult<ProviderMetricsDto>> GetProviderMetricsAsync(CancellationToken ct = default)
        => Map<ProviderMetricsDto>(await payment.GetProviderMetricsAsync(ct));

    public async Task<OwnerReadResult<MerchantCountsDto>> GetMerchantCountsAsync(CancellationToken ct = default)
        => Map<MerchantCountsDto>(await merchant.GetMerchantCountsAsync(ct));

    private static OwnerReadResult<T> Map<T>(OwnerReadResult<JsonElement> raw)
    {
        if (raw.Status != "ok")
            return OwnerReadResult<T>.Unavailable();

        var el = raw.Data;
        if (el.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return OwnerReadResult<T>.Unavailable();

        if (el.ValueKind == JsonValueKind.Object
            && el.TryGetProperty("data", out var inner)
            && inner.ValueKind is not JsonValueKind.Undefined and not JsonValueKind.Null)
        {
            el = inner;
        }

        try
        {
            var typed = JsonSerializer.Deserialize<T>(el.GetRawText(), JsonOptions);
            return typed is null ? OwnerReadResult<T>.Unavailable() : OwnerReadResult<T>.Ok(typed);
        }
        catch
        {
            return OwnerReadResult<T>.Unavailable();
        }
    }
}
