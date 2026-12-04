namespace AllTech.Merchants.Implementation.DTOs;

public sealed record MerchantDashboardCardDto(
    string Key,
    string Label,
    decimal Value,
    string FormattedValue,
    string Currency,
    string? Delta,
    bool? Positive,
    string Status,
    string? Hint = null);

public sealed record MerchantTrendPointDto(string Date, decimal Volume, decimal SuccessRate);

public sealed record MerchantAlertDto(
    string Id,
    string Type,
    string Severity,
    string Title,
    string Message,
    int Counter,
    string? ActionUrl,
    string? ActionLabel = null);

public sealed record MerchantRecentTransactionDto(
    string Ref,
    string Customer,
    string Method,
    decimal Amount,
    string FormattedAmount,
    string Status,
    string Time,
    string RailKey);

public sealed record MerchantDashboardResponse(
    MerchantDashboardCardDto TodaysSales,
    MerchantDashboardCardDto SuccessRate,
    MerchantDashboardCardDto Pending,
    MerchantDashboardCardDto Balance,
    IReadOnlyList<MerchantTrendPointDto> Trends7Days,
    IReadOnlyList<MerchantTrendPointDto> Trends30Days,
    IReadOnlyList<MerchantRecentTransactionDto> LatestTransactions,
    IReadOnlyList<MerchantAlertDto> Alerts,
    int FraudAlertCount,
    DateTime AsOf);
