using System;
using System.Collections.Generic;

namespace AllTech.Payments.Implementation.DTOs;

// Shapes read by Admin's PaymentOwnerClient (see Admin.Implementation/OwnerMetrics/OwnerMetricsContracts.cs).
// Property names must stay in step with those records.

public record TransactionMetricsDto(
    DateTime AsOf,
    string Source,
    decimal TodayVolumeEtb,
    decimal SuccessRate,
    decimal FailureRate,
    IReadOnlyList<RecentTxnSeedDto> Recent,
    IReadOnlyList<TrendPointSeedDto> Series);

public record RecentTxnSeedDto(string Ref, string Merchant, string Method, string Amount, string Status, string Time);

public record TrendPointSeedDto(string Date, decimal Volume, decimal SuccessRate);

public record ProviderMetricsDto(
    DateTime AsOf,
    string Source,
    IReadOnlyList<ProviderHealthSeedDto> Providers,
    IReadOnlyList<MethodMixSeedDto> MethodMix);

public record ProviderHealthSeedDto(string Name, string Status, string Tone, string? LatencyMs);

public record MethodMixSeedDto(string Name, decimal Share);

public record FraudCountsDto(DateTime AsOf, string Source, int OpenFlags);
