using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Interfaces;

public record MerchantLedgerBalanceDto(
    Guid MerchantId,
    long TotalCredits,
    long TotalDebits,
    long AvailableBalance,
    string Currency,
    int TotalSettledTransactions);

public record LedgerEntrySummaryDto(
    Guid Id,
    Guid AccountId,
    string AccountType,
    Guid? TransactionId,
    long Amount,
    string Currency,
    string EntryType,
    string? Description,
    DateTime CreatedAtUtc);

public interface ILedgerService
{
    Task<Transaction> SettlePaymentToLedgerAsync(
        Guid paymentIntentId,
        Guid? paymentAttemptId = null,
        CancellationToken cancellationToken = default);

    Task<Transaction> SettleRefundToLedgerAsync(
        Guid paymentIntentId,
        long refundAmount,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<Transaction> SettlePayoutToLedgerAsync(
        Payout payout,
        CancellationToken cancellationToken = default);

    Task<MerchantLedgerBalanceDto> GetMerchantBalanceAsync(
        Guid merchantId,
        string currency = "ETB",
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LedgerEntrySummaryDto>> GetMerchantEntriesAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default);
}
