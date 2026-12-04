using System;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Interfaces;

public record SettlementCalculationRequestDto(
    Guid MerchantId,
    DateTime? CutoffTimeUtc = null,
    string Currency = "ETB");

public record SettlementCalculationResultDto(
    Guid MerchantId,
    string Currency,
    DateTime CutoffTimeUtc,
    long GrossSettledVolume,
    long PlatformFees,
    long TotalRefunds,
    long TotalPayoutsDisbursed,
    long TotalPayoutsPending,
    long SettleableBalance,
    long CurrentLedgerBalance,
    int SettledTransactionCount,
    int RefundCount,
    int PayoutCount);

public interface ISettlementService
{
    Task<SettlementCalculationResultDto> CalculateSettlementAsync(
        SettlementCalculationRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PagedResult<SettlementBatchDto>> GetMerchantBatchesAsync(
        Guid merchantId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}
