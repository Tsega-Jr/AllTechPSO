namespace AllTech.Payments.Implementation.Admin;

// Staff-facing read models for the AllTech Admin Portal (api/v1/admin/...).
// These are deliberately separate from the merchant-facing DTOs so the admin
// contract can evolve without changing what merchants see.

public sealed record AdminTransactionDto(
    Guid Id,
    Guid MerchantId,
    Guid? PaymentIntentId,
    Guid? PaymentAttemptId,
    string Type,
    string Status,
    long Amount,
    string Currency,
    long AmountRefunded,
    long FeeAmount,
    long TaxAmount,
    bool SettledToLedger,
    string? ProviderReference,
    string? FailureCode,
    string? FailureMessage,
    DateTime CreatedAtUtc,
    DateTime? CapturedAtUtc);

public sealed record AdminPaymentAttemptDto(
    Guid Id,
    Guid PaymentIntentId,
    int AttemptNumber,
    string? ProviderCode,
    string Status,
    long Amount,
    string Currency,
    string? ProviderReference,
    string? ProviderTransactionId,
    string? FailureCode,
    string? FailureMessage,
    DateTime StartedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record AdminPaymentIntentDto(
    Guid Id,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? MerchantOrderId,
    string? OrderReference,
    string? PreferredProvider,
    DateTime? ExpiresAtUtc,
    DateTime CreatedAtUtc);

public sealed record AdminLedgerEntryDto(
    Guid Id,
    Guid AccountId,
    Guid? TransactionId,
    long Amount,
    string Currency,
    string? EntryType,
    string? Description,
    DateTime CreatedAtUtc);

public sealed record AdminPayoutDto(
    Guid Id,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? DestinationType,
    string? DestinationRef,
    string? ProviderReference,
    string? FailureReason,
    bool RequiresComplianceHold,
    DateTime CreatedAtUtc);

public sealed record AdminSettlementBatchDto(
    Guid Id,
    Guid MerchantId,
    string BatchReference,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    long GrossAmountMinorUnits,
    long FeeAmountMinorUnits,
    long NetAmountMinorUnits,
    string Currency,
    string Status,
    int ItemCount,
    DateTime CreatedAtUtc);

public sealed record AdminSettlementItemDto(
    Guid Id,
    Guid SettlementBatchId,
    Guid PaymentAttemptId,
    long AmountMinorUnits,
    long FeeAmountMinorUnits,
    string Currency);

public sealed record AdminReconciliationRunDto(
    Guid Id,
    string ProviderCode,
    Guid? MerchantId,
    string Currency,
    DateTime StatementDate,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    long TotalAmountClaimed,
    long TotalFeesClaimed,
    int TotalLineItems,
    string Status,
    DateTime CreatedAtUtc);

public sealed record AdminReconciliationExceptionDto(
    Guid Id,
    Guid StatementId,
    string ProviderCode,
    Guid? MerchantId,
    string? ProviderTransactionId,
    string? ProviderReference,
    long ProviderAmount,
    long? InternalAmount,
    long? AmountDiscrepancy,
    string MatchStatus,
    string? ExceptionStatus,
    string? DiscrepancyReason,
    Guid? MatchedTransactionId,
    DateTime CreatedAtUtc);

// ── Query filters ─────────────────────────────────────────────────────────

public sealed record AdminPageRequest(int Page = 1, int PageSize = 25);

public sealed record AdminTransactionFilter(
    Guid? MerchantId = null,
    string? Status = null,
    string? Type = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    long? MinAmount = null,
    long? MaxAmount = null,
    string? Search = null,
    AdminPageRequest? Paging = null);

public sealed record AdminPaymentIntentFilter(
    Guid? MerchantId = null,
    string? Status = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    string? Search = null,
    AdminPageRequest? Paging = null);

public sealed record AdminPayoutFilter(
    Guid? MerchantId = null,
    string? Status = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    AdminPageRequest? Paging = null);

public sealed record AdminSettlementFilter(
    Guid? MerchantId = null,
    string? Status = null,
    string? Currency = null,
    AdminPageRequest? Paging = null);

public sealed record AdminLedgerEntryFilter(
    Guid? AccountId = null,
    Guid? TransactionId = null,
    string? Currency = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    AdminPageRequest? Paging = null);

public sealed record AdminReconciliationExceptionFilter(
    string? ProviderCode = null,
    string? Status = null,
    AdminPageRequest? Paging = null);
