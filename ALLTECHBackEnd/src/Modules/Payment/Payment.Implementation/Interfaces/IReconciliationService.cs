using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Payments.Implementation.Interfaces;

public record ReconciliationLineItemDto(
    string ProviderTransactionId,
    string? ProviderReference,
    long ProviderAmount,
    long ProviderFee,
    string Currency,
    DateTime ProviderTransactionDate);

public record IngestStatementRequestDto(
    string ProviderCode,
    Guid? MerchantId,
    DateTime StatementDate,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    string Currency = "ETB",
    string? SourceReference = null,
    IReadOnlyList<ReconciliationLineItemDto>? LineItems = null);

public record ReconciliationStatementDto(
    Guid Id,
    string ProviderCode,
    Guid? MerchantId,
    string Currency,
    DateTime StatementDate,
    DateTime PeriodStart,
    DateTime PeriodEnd,
    long TotalAmountClaimed,
    long TotalFeesClaimed,
    int TotalLineItems,
    string Status,
    string? SourceReference,
    int MatchedCount,
    int UnmatchedCount,
    int DisputedCount,
    DateTime CreatedAtUtc);

public record ReconciliationItemDto(
    Guid Id,
    Guid StatementId,
    string ProviderTransactionId,
    long ProviderAmount,
    long ProviderFee,
    string Currency,
    DateTime ProviderTransactionDate,
    string MatchStatus,
    Guid? MatchedTransactionId,
    long? InternalAmount,
    long? AmountDiscrepancy,
    long? FeeDiscrepancy,
    string? DiscrepancyReason,
    string? ExceptionStatus,
    string? Notes);

public record UpdateExceptionRequestDto(
    string ExceptionStatus,
    string? Notes = null);

public interface IReconciliationService
{
    Task<ReconciliationStatementDto> IngestStatementAsync(
        IngestStatementRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ReconciliationStatementDto> RunMatchingAsync(
        Guid statementId,
        CancellationToken cancellationToken = default);

    Task<ReconciliationStatementDto> GetStatementAsync(
        Guid statementId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReconciliationStatementDto>> GetStatementsAsync(
        Guid? merchantId = null,
        string? providerCode = null,
        string? status = null,
        int limit = 50,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ReconciliationItemDto>> GetExceptionsAsync(
        Guid statementId,
        string? matchStatus = null,
        CancellationToken cancellationToken = default);

    Task<ReconciliationItemDto> UpdateExceptionAsync(
        Guid itemId,
        UpdateExceptionRequestDto request,
        CancellationToken cancellationToken = default);

    Task<ReconciliationSummaryDto> RunAsync(
        DateTime fromUtc,
        DateTime toUtc,
        string providerCode,
        CancellationToken cancellationToken = default);
}
