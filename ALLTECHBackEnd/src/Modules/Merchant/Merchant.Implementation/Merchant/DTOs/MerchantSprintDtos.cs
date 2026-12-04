using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace AllTech.Merchants.Implementation.DTOs;

public sealed record MerchantPaymentStatusInquiryDto(
    string TransactionId,
    string Status,
    bool IsPaid,
    string? ProviderReference,
    string Message,
    DateTime CheckedAtUtc,
    bool RateLimited = false,
    int? RetryAfterSeconds = null);

public sealed record MerchantRefundRequestDto(
    [param: Required] string TransactionRef,
    [param: Range(1, long.MaxValue, ErrorMessage = "Refund amount must be greater than zero.")] long AmountMinorUnits,
    [param: Required, StringLength(500)] string Reason,
    [param: StringLength(1000)] string? CustomerNote = null);

public sealed record RefundEligibilityResultDto(
    bool IsEligible,
    bool IsPaid,
    string PaidLabel,
    bool IsInsideWindow,
    string WindowLabel,
    int DaysRemaining,
    bool IsAmountWithinBalance,
    string BalanceLabel,
    long MaxRefundableAmountMinorUnits,
    IReadOnlyList<string> Errors);

public sealed record MerchantSettlementBatchItemDto(
    string Id,
    string OrderReference,
    string Method,
    long AmountMinorUnits,
    long FeeMinorUnits,
    long NetMinorUnits,
    DateTime CreatedAtUtc);

public sealed record MerchantSettlementBatchDto(
    string BatchReference,
    string Period,
    DateTime DisbursedAtUtc,
    int TransactionsCount,
    long GrossAmountMinorUnits,
    long FeeAmountMinorUnits,
    long NetAmountMinorUnits,
    string? Status,
    string? Destination,
    string? BankReference,
    IReadOnlyList<MerchantSettlementBatchItemDto>? Items = null);

public sealed record MerchantSettlementViewDto(
    long AvailableBalanceMinorUnits,
    long PendingBalanceMinorUnits,
    long SettleableBalanceMinorUnits,
    long TotalSettledMinorUnits,
    string Currency,
    string? Schedule,
    string? NextPayoutDate,
    IReadOnlyList<MerchantSettlementBatchDto> Batches);

