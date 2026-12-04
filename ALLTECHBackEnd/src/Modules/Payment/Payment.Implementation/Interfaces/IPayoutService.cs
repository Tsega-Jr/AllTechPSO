using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record CreatePayoutRequestDto(
    Guid MerchantId,
    long Amount,
    string Currency = "ETB",
    string DestinationType = "bank_account",
    string DestinationRef = "",
    string? Description = null,
    string? Metadata = null,
    string? IdempotencyKey = null);

public record PayoutDto(
    Guid Id,
    Guid MerchantId,
    long Amount,
    string Currency,
    string Status,
    string? DestinationType,
    string? DestinationRef,
    string? BankFileReference,
    bool RequiresComplianceHold,
    DateTime? CutoffTime,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public interface IPayoutService
{
    Task<PayoutDto> RequestPayoutAsync(
        CreatePayoutRequestDto request,
        CancellationToken cancellationToken = default);

    Task<PayoutDto> ApprovePayoutAsync(
        Guid payoutId,
        string? approvedBy = null,
        CancellationToken cancellationToken = default);

    Task<PayoutDto> CancelPayoutAsync(
        Guid payoutId,
        string? reason = null,
        CancellationToken cancellationToken = default);

    Task<PayoutDto> GetPayoutByIdAsync(
        Guid payoutId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PayoutDto>> GetMerchantPayoutsAsync(
        Guid merchantId,
        int limit = 50,
        CancellationToken cancellationToken = default);
}
