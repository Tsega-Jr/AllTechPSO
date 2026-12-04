namespace AllTech.Admin.Implementation.Interfaces;

public sealed record DashboardSection<T>(string Status, DateTime AsOf, T? Data)
{
    public static DashboardSection<T> Ok(T data, DateTime? asOf = null)
        => new("ok", asOf ?? DateTime.UtcNow, data);

    public static DashboardSection<T> Unavailable(DateTime? asOf = null)
        => new("unavailable", asOf ?? DateTime.UtcNow, default);

    public static DashboardSection<T> NoData(DateTime? asOf = null)
        => new("no_data", asOf ?? DateTime.UtcNow, default);
}

public sealed record KpiCardDto(
    string Key,
    string Label,
    string? Value,
    string? Unit,
    string? Delta,
    bool? Positive,
    string Status,
    bool PaymentScoped);

public sealed record ProviderHealthDto(string Name, string Status, string Tone, string? Latency);
public sealed record MethodShareDto(string Name, decimal Share);
public sealed record RecentTransactionDto(string Ref, string Merchant, string Method, string Amount, string Status, string Time);
public sealed record WorkQueueLinkDto(string Label, string Path, int? Count, string Status);
public sealed record WorkQueueDto(IReadOnlyList<WorkQueueLinkDto> Links);

public sealed record DashboardOverviewDto(
    DateTime AsOf,
    IReadOnlyList<KpiCardDto> Kpis,
    DashboardSection<IReadOnlyList<ProviderHealthDto>> ProviderHealth,
    DashboardSection<IReadOnlyList<MethodShareDto>> MethodMix,
    DashboardSection<IReadOnlyList<RecentTransactionDto>> RecentTransactions,
    DashboardSection<WorkQueueDto> WorkQueue);

public sealed record DashboardTrendsDto(
    int Days,
    DateTime AsOf,
    DashboardSection<IReadOnlyList<TrendPointDto>> Series);

public sealed record TrendPointDto(string Date, decimal? Volume, decimal? SuccessRate);

public interface IDashboardService
{
    Task<DashboardOverviewDto> GetOverviewAsync(bool canViewPayments, CancellationToken ct = default);
    Task<DashboardTrendsDto> GetTrendsAsync(int days, bool canViewPayments, CancellationToken ct = default);
    Task<DashboardSection<IReadOnlyList<ProviderHealthDto>>> GetProviderHealthAsync(bool canViewPayments, CancellationToken ct = default);
    Task<DashboardSection<WorkQueueDto>> GetWorkQueueAsync(CancellationToken ct = default);
}
