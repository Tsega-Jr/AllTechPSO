using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record CreateRefundRequestDto
{
    public Guid PaymentIntentId { get; init; }
    public long Amount { get; init; }
    public string? Reason { get; init; }
}

public record RefundDto(
    Guid Id,
    Guid PaymentIntentId,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? Reason,
    long TotalRefunded,
    long RemainingBalance,
    DateTime CreatedAtUtc);

public interface IRefundService
{
    Task<RefundDto> CreateRefundAsync(
        CreateRefundRequestDto request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefundDto>> GetRefundsForIntentAsync(
        Guid paymentIntentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RefundDto>> GetRefundsForMerchantAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default);
}
