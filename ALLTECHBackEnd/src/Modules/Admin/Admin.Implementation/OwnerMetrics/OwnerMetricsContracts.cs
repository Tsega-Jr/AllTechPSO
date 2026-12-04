namespace AllTech.Admin.Implementation.OwnerMetrics;

// Shapes Admin expects from the owning modules' internal metrics endpoints
// (Payment: internal/v1/metrics/transactions|providers; Merchant: internal/v1/metrics/merchants).
// When an owner is unreachable its dashboard sections render as "unavailable".
// Exceptions, risk and finance-queue counts are not read here: they come from Payment's
// /api/v1/admin endpoints, which need the user's token, so the browser reads them.

public sealed record TransactionMetricsDto(
    DateTime AsOf,
    string Source,
    decimal TodayVolumeEtb,
    decimal SuccessRate,
    decimal FailureRate,
    IReadOnlyList<RecentTxnSeedDto> Recent,
    IReadOnlyList<TrendPointSeedDto> Series);

public sealed record RecentTxnSeedDto(string Ref, string Merchant, string Method, string Amount, string Status, string Time);
public sealed record TrendPointSeedDto(string Date, decimal Volume, decimal SuccessRate);

public sealed record ProviderMetricsDto(
    DateTime AsOf,
    string Source,
    IReadOnlyList<ProviderHealthSeedDto> Providers,
    IReadOnlyList<MethodMixSeedDto> MethodMix);

public sealed record ProviderHealthSeedDto(string Name, string Status, string Tone, string? LatencyMs);
public sealed record MethodMixSeedDto(string Name, decimal Share);

public sealed record MerchantCountsDto(
    DateTime AsOf,
    string Source,
    int ActiveMerchants,
    int PendingReviews,
    int PendingApprovals);
