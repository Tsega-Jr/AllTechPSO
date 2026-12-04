using System.IO;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IAdminPaymentQueryService
{
    Task<PagedResult<AdminTransactionDto>> ListTransactionsAsync(AdminTransactionFilter filter, CancellationToken ct = default);
    Task<PagedResult<AdminPaymentAttemptListDto>> ListPaymentAttemptsAsync(AdminPaymentAttemptFilter filter, CancellationToken ct = default);
    Task<AdminTransactionDetailDto> GetTransactionAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminPaymentAttemptDto>> GetTransactionAttemptsAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminLedgerEntryDto>> GetTransactionLedgerEntriesAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTimelineEventDto>> GetTransactionTimelineAsync(Guid id, CancellationToken ct = default);
    Task ExportTransactionsAsync(AdminTransactionFilter filter, Stream output, CancellationToken ct = default);

    Task<PagedResult<AdminPaymentIntentDto>> ListPaymentIntentsAsync(AdminTransactionFilter filter, CancellationToken ct = default);
    Task<AdminPaymentIntentDto> GetPaymentIntentAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTransactionDto>> GetPaymentIntentTransactionsAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTimelineEventDto>> GetPaymentIntentTimelineAsync(Guid id, CancellationToken ct = default);

    Task<PagedResult<AdminRefundDto>> ListRefundsAsync(AdminRefundFilter filter, CancellationToken ct = default);
    Task<AdminRefundDto> GetRefundAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminRefundDto>> GetTransactionRefundsAsync(Guid transactionId, CancellationToken ct = default);
    Task<AdminFinancialSummaryDto> GetRefundSummaryAsync(CancellationToken ct = default);

    Task<PagedResult<AdminPayoutDto>> ListPayoutsAsync(AdminPayoutFilter filter, CancellationToken ct = default);
    Task<AdminPayoutDto> GetPayoutAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminPayoutAttemptDto>> GetPayoutAttemptsAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTimelineEventDto>> GetPayoutTimelineAsync(Guid id, CancellationToken ct = default);
    Task<AdminFinancialSummaryDto> GetPayoutSummaryAsync(CancellationToken ct = default);

    Task<PagedResult<AdminSettlementDto>> ListSettlementsAsync(AdminSettlementFilter filter, CancellationToken ct = default);
    Task<AdminSettlementDto> GetSettlementAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminSettlementItemDto>> GetSettlementItemsAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTimelineEventDto>> GetSettlementTimelineAsync(Guid id, CancellationToken ct = default);
    Task<AdminFinancialSummaryDto> GetSettlementSummaryAsync(CancellationToken ct = default);

    Task<PagedResult<AdminLedgerAccountDto>> ListLedgerAccountsAsync(AdminPageQuery query, Guid? merchantId, string? currency, CancellationToken ct = default);
    Task<AdminLedgerAccountDto> GetLedgerAccountAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<AdminLedgerEntryDto>> ListLedgerEntriesAsync(AdminLedgerEntryFilter filter, CancellationToken ct = default);
    Task<AdminLedgerEntryDto> GetLedgerEntryAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminLedgerEntryDto>> GetLedgerEntriesForTransactionAsync(Guid transactionId, CancellationToken ct = default);
    Task<MerchantLedgerBalanceDto> GetMerchantLedgerBalanceAsync(Guid merchantId, string currency, CancellationToken ct = default);

    Task<PagedResult<AdminReconciliationRunDto>> ListReconciliationRunsAsync(AdminPageQuery query, string? status, string? providerCode, CancellationToken ct = default);
    Task<AdminReconciliationRunDto> GetReconciliationRunAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminReconciliationExceptionDto>> GetReconciliationRunItemsAsync(Guid id, string? matchStatus, CancellationToken ct = default);
    Task<PagedResult<AdminReconciliationExceptionDto>> ListReconciliationExceptionsAsync(AdminPageQuery query, string? status, CancellationToken ct = default);
    Task<AdminReconciliationExceptionDto> GetReconciliationExceptionAsync(Guid id, CancellationToken ct = default);
    Task<AdminFinancialSummaryDto> GetReconciliationSummaryAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AdminFeeInvoiceDto>> ListFeeInvoicesAsync(CancellationToken ct = default);
    Task<PagedResult<AdminDisputeDto>> ListDisputesAsync(AdminPageQuery query, string? status, CancellationToken ct = default);
    Task<AdminDisputeDto> GetDisputeAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminTimelineEventDto>> GetDisputeTimelineAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<RiskRuleDto>> ListRiskRulesAsync(CancellationToken ct = default);
    Task<PagedResult<AdminRiskAlertDto>> ListRiskAlertsAsync(AdminPageQuery query, CancellationToken ct = default);
    Task<AdminRiskAlertDto> GetRiskAlertAsync(Guid id, CancellationToken ct = default);
    Task<PagedResult<AdminDisputeDto>> ListRiskInvestigationsAsync(AdminPageQuery query, CancellationToken ct = default);
    Task<PagedResult<AdminFinancialExceptionDto>> ListFinancialExceptionsAsync(AdminPageQuery query, string? status, CancellationToken ct = default);
    Task<AdminFinancialExceptionDto> GetFinancialExceptionAsync(Guid id, CancellationToken ct = default);
    Task<AdminFinancialSummaryDto> GetRiskSummaryAsync(CancellationToken ct = default);

    Task<IReadOnlyList<AdminRoutingRuleDto>> ListRoutingRulesAsync(CancellationToken ct = default);
    Task<AdminRoutingRuleDto> GetRoutingRuleAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobDto>> ListJobsAsync(CancellationToken ct = default);
    Task<AdminJobDto> GetJobAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobExecutionDto>> GetJobExecutionsAsync(string id, CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobExecutionDto>> ListFailedJobsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobDto>> ListPayoutSchedulesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobDto>> ListSettlementSchedulesAsync(CancellationToken ct = default);
    Task<IReadOnlyList<AdminJobDto>> ListReconciliationSchedulesAsync(CancellationToken ct = default);
}
