using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.Enums.Providers;

namespace AllTech.Payments.Implementation.DTOs;

public record AdminPageQuery(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null);

public record AdminTransactionFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    string? Reference = null,
    Guid? MerchantId = null,
    string? Provider = null,
    string? Status = null,
    string? Currency = null,
    long? MinAmount = null,
    long? MaxAmount = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null,
    string? CustomerReference = null,
    string? FailureReason = null,
    string? Type = null);

public record AdminPaymentAttemptFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    Guid? MerchantId = null,
    string? Status = null,
    string? Provider = null,
    string? Currency = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null,
    string? Type = null);

public record AdminRefundFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    Guid? MerchantId = null,
    Guid? TransactionId = null,
    Guid? PaymentIntentId = null,
    string? Status = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null);

public record AdminPayoutFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    Guid? MerchantId = null,
    string? Status = null,
    string? Currency = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null);

public record AdminSettlementFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    Guid? MerchantId = null,
    string? Status = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null);

public record AdminLedgerEntryFilter(
    int PageNumber = 1,
    int PageSize = 25,
    string? Search = null,
    string? SortBy = null,
    string? SortDirection = null,
    Guid? AccountId = null,
    Guid? MerchantId = null,
    Guid? TransactionId = null,
    string? EntryType = null,
    string? Currency = null,
    DateTime? StartDate = null,
    DateTime? EndDate = null);

public record AdminReasonRequest(string? Reason, string? IdempotencyKey, string? ApprovalReference);
public record AdminRefundDecisionRequest(string? Reason, string? IdempotencyKey, string? ApprovalReference);
public record AdminPayoutHoldRequest(string? Reason, string? IdempotencyKey, string? ApprovalReference);
public record AdminPayoutRetryRequest(string? Reason, string? IdempotencyKey, string? ApprovalReference);
public record AdminSettlementRecalculationRequest(DateTime? CutoffTimeUtc, string? Currency, string? IdempotencyKey, string? ApprovalReference);
public record AdminLedgerAdjustmentRequest(
    Guid DebitAccountId,
    Guid CreditAccountId,
    long Amount,
    string Currency,
    string Reason,
    Guid? MerchantId,
    string? IdempotencyKey,
    string? ApprovalReference);
public record AdminReconciliationRunRequest(
    string? ProviderCode,
    Guid? MerchantId,
    DateTime? PeriodStart,
    DateTime? PeriodEnd,
    DateTime? StatementDate,
    string Currency,
    string? SourceReference,
    string? IdempotencyKey,
    IReadOnlyList<ReconciliationLineItemDto>? LineItems);
public record AdminExceptionAssignmentRequest(string? Assignee, string? Reason, string? IdempotencyKey);
public record AdminExceptionResolutionRequest(string? Resolution, string? Notes, string? IdempotencyKey, string? ApprovalReference);
public record AdminProviderAvailabilityRequest(string Status, string? Reason, string? IdempotencyKey, string? ApprovalReference);
public record AdminProviderConfigurationRequest(string? BaseUrl, string? MetadataJson, bool? IsConfigured, string? IdempotencyKey, string? ApprovalReference);
public record AdminRiskDecisionRequest(string Decision, string? Reason, string? IdempotencyKey, string? ApprovalReference);

public record AdminTimelineEventDto(
    DateTime AtUtc,
    string Event,
    string? Status,
    string? Detail,
    string? Actor);

public record AdminTransactionDto(
    Guid Id,
    Guid MerchantId,
    Guid? PaymentIntentId,
    Guid? PaymentAttemptId,
    Guid? CustomerId,
    string? CustomerReference,
    string Type,
    string Status,
    long Amount,
    string Currency,
    long AmountRefunded,
    long FeeAmount,
    string? Provider,
    string? ProviderReference,
    string? FailureCode,
    string? FailureMessage,
    string? Description,
    bool SettledToLedger,
    DateTime CreatedAtUtc,
    DateTime? AuthorizedAt,
    DateTime? CapturedAt);

public record AdminTransactionDetailDto(
    AdminTransactionDto Transaction,
    IReadOnlyList<AdminPaymentAttemptDto> Attempts,
    IReadOnlyList<AdminLedgerEntryDto> LedgerEntries,
    IReadOnlyList<AdminTimelineEventDto> Timeline);

public record AdminPaymentAttemptDto(
    Guid Id,
    Guid PaymentIntentId,
    Guid MerchantId,
    string? ProviderCode,
    int AttemptNumber,
    string Status,
    long Amount,
    string Currency,
    string? ProviderReference,
    string? FailureCode,
    string? FailureMessage,
    DateTime StartedAt,
    DateTime? CompletedAt);

public record AdminPaymentAttemptListDto(
    Guid Id,
    Guid PaymentIntentId,
    Guid MerchantId,
    string? ProviderCode,
    int AttemptNumber,
    string Status,
    long Amount,
    string Currency,
    string? ProviderReference,
    string? FailureCode,
    string? FailureMessage,
    DateTime StartedAt,
    DateTime? CompletedAt,
    Guid? TransactionId,
    string? TransactionType,
    string? TransactionStatus,
    string? TransactionReference,
    long? TransactionAmount,
    string? TransactionCurrency,
    DateTime? TransactionCreatedAtUtc);

public record AdminPaymentIntentDto(
    Guid Id,
    string Reference,
    Guid MerchantId,
    Guid? CustomerId,
    long Amount,
    string Currency,
    string Status,
    string? PreferredProvider,
    string? FailureReason,
    string? ExpirationReason,
    DateTime CreatedAtUtc,
    DateTime? ExpiresAt);

public record AdminRefundDto(
    Guid Id,
    Guid? OriginalTransactionId,
    Guid PaymentIntentId,
    Guid MerchantId,
    long OriginalAmount,
    long PreviouslyRefundedAmount,
    long RemainingRefundableAmount,
    long RequestedAmount,
    string Currency,
    string Status,
    string? Reason,
    string? ProviderRefundReference,
    string? RiskIndicator,
    IReadOnlyList<AdminTimelineEventDto> ApprovalHistory,
    DateTime CreatedAtUtc);

public record AdminFinancialSummaryDto(
    int Count,
    long TotalAmount,
    string Currency,
    IReadOnlyDictionary<string, int> ByStatus);

public record AdminPayoutDto(
    Guid Id,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? DestinationType,
    string? MaskedBeneficiary,
    long? AvailableBalanceAtValidation,
    string? ProviderReference,
    string? ProviderResponse,
    bool RequiresComplianceHold,
    string? HoldReason,
    string? FailureReason,
    IReadOnlyList<AdminTimelineEventDto> ApprovalHistory,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public record AdminPayoutAttemptDto(
    Guid Id,
    string Status,
    string? ProviderReference,
    string? Detail,
    DateTime AtUtc);

public record AdminSettlementDto(
    Guid Id,
    Guid MerchantId,
    string BatchReference,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    long GrossAmount,
    long RefundDeductions,
    long Chargebacks,
    long Fees,
    long Reserves,
    long Adjustments,
    long NetAmount,
    int IncludedTransactionCount,
    string Currency,
    string Status,
    string? ReconciliationStatus,
    DateTime CreatedAtUtc);

public record AdminSettlementItemDto(
    Guid Id,
    Guid PaymentAttemptId,
    long Amount,
    long FeeAmount,
    string Currency);

public record AdminLedgerAccountDto(
    Guid Id,
    Guid? MerchantId,
    string Type,
    string Currency,
    string Name,
    long DebitTotal,
    long CreditTotal,
    long Balance);

public record AdminLedgerEntryDto(
    Guid Id,
    Guid AccountId,
    string? AccountType,
    Guid? MerchantId,
    Guid? TransactionId,
    long Amount,
    string Currency,
    string EntryType,
    string? Description,
    DateTime PostingDateUtc,
    Guid? ReversalOfEntryId);

public record AdminReconciliationRunDto(
    Guid Id,
    string ProviderCode,
    Guid? MerchantId,
    string Currency,
    DateTime StatementDate,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    long ExpectedAmount,
    long ActualAmount,
    long Difference,
    int TotalLineItems,
    int MatchedCount,
    int UnmatchedCount,
    int DuplicateCount,
    int MissingCount,
    string Status,
    string? SourceReference,
    DateTime CreatedAtUtc);

public record AdminReconciliationExceptionDto(
    Guid Id,
    Guid StatementId,
    string? ProviderTransactionId,
    long ProviderAmount,
    long? InternalAmount,
    long? AmountDiscrepancy,
    string MatchStatus,
    string? ExceptionStatus,
    string? DiscrepancyReason,
    string? Notes,
    string? Assignee,
    DateTime CreatedAtUtc);

public record AdminFeeInvoiceDto(
    Guid Id,
    string InvoiceNumber,
    Guid MerchantId,
    Guid? SettlementBatchId,
    long FeeAmount,
    long VatAmount,
    long TotalAmount,
    string Currency,
    string Status,
    DateTime IssuedAt);

public record AdminDisputeDto(
    Guid Id,
    Guid MerchantId,
    Guid? PaymentIntentId,
    string CaseType,
    string Status,
    string? Description,
    DateTime CreatedAtUtc,
    DateTime? DeadlineUtc,
    DateTime? ResolvedAtUtc);

public record AdminRiskAlertDto(
    Guid Id,
    string Source,
    string SubjectType,
    Guid SubjectId,
    string Result,
    string? Detail,
    DateTime CreatedAtUtc,
    bool Open);

public record AdminFinancialExceptionDto(
    Guid Id,
    string Kind,
    string Status,
    Guid? MerchantId,
    Guid? RelatedId,
    string? Summary,
    string? Assignee,
    DateTime CreatedAtUtc);

public record AdminProviderIntegrationDto(
    Guid Id,
    string ProviderCode,
    string DisplayName,
    ProviderType ProviderType,
    IntegrationStatus Status,
    bool IsConfigured,
    string? BaseUrl,
    string? EnvironmentHint);

public record AdminProviderCredentialDto(
    Guid Id,
    Guid ProviderIntegrationId,
    CredentialType CredentialType,
    string Name,
    bool IsActive,
    string MaskedSecret,
    DateTime? ExpiresAtUtc,
    DateTime? LastRotatedAtUtc,
    string? LastRotatedBy);

public record AdminRoutingRuleDto(
    Guid Id,
    string Name,
    Guid? MerchantId,
    int Priority,
    string Status,
    string Strategy,
    string Conditions,
    string ProviderOrder,
    DateTime CreatedAtUtc);

public record AdminJobDto(
    string Id,
    string Name,
    string Kind,
    string Status,
    string? Schedule,
    string? Detail);

public record AdminJobExecutionDto(
    Guid Id,
    string JobId,
    string Status,
    int Attempts,
    DateTime? NextAttemptAtUtc,
    DateTime? ProcessedAtUtc,
    string? LastError,
    string? CorrelationId);

public record AdminCommandResultDto(
    bool Succeeded,
    string Operation,
    Guid TargetId,
    string Status,
    string? Message,
    string? IdempotencyKey,
    string? ApprovalReference);

public record AdminMetricCountDto(DateTime AsOf, string Source, int Count, long AmountMinorUnits, string Currency);
