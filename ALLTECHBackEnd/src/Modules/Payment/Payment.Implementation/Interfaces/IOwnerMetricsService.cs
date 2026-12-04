using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;

namespace AllTech.Payments.Implementation.Interfaces;

/// <summary>
/// Platform-wide read models for Admin's dashboard (internal/v1 routes).
/// </summary>
public interface IOwnerMetricsService
{
    Task<TransactionMetricsDto> GetTransactionMetricsAsync(CancellationToken cancellationToken = default);

    Task<ProviderMetricsDto> GetProviderMetricsAsync(CancellationToken cancellationToken = default);

    Task<FraudCountsDto> GetFraudCountsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetRefundMetricsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetPayoutMetricsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetSettlementMetricsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetReconciliationMetricsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetLedgerMetricsAsync(CancellationToken cancellationToken = default);

    Task<AdminMetricCountDto> GetExceptionMetricsAsync(CancellationToken cancellationToken = default);
}
