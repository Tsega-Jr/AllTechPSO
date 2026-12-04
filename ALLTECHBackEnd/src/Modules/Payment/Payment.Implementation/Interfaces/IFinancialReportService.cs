using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record ProviderVolumeDto(
    string ProviderCode,
    long Volume,
    long FeeAmount,
    int TransactionCount,
    double PercentageShare);

public record MerchantFinancialSummaryDto(
    Guid MerchantId,
    long GrossProcessedVolume,
    long TotalPlatformFees,
    long NetSettledAmount,
    long TotalRefundedAmount,
    long AvailableBalance,
    int TotalTransactionsCount,
    int SuccessfulCount,
    int FailedCount,
    int RefundCount,
    string Currency,
    DateTime FromUtc,
    DateTime ToUtc,
    IReadOnlyList<ProviderVolumeDto> ProviderBreakdown);

public interface IFinancialReportService
{
    Task<MerchantFinancialSummaryDto> GetMerchantFinancialSummaryAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProviderVolumeDto>> GetProviderVolumeBreakdownAsync(
        Guid merchantId,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        CancellationToken cancellationToken = default);
}
