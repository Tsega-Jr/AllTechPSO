using System;
using System.Threading;
using System.Threading.Tasks;
using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

/// <summary>
/// Domain policy engine for merchant self-service refund requests (MER-02-T05).
/// Enforces business rules:
/// 1. Transaction must be paid (SUCCEEDED/CAPTURED).
/// 2. Must be inside the eligible refund window (max 90 days).
/// 3. Refund amount must be > 0 and within refundable remaining balance and merchant balance.
/// 4. Velocity limit enforcement (max requests per time window to prevent fraud/drain attacks).
/// </summary>
public interface IRefundPolicyService
{
    Task<RefundEligibilityResultDto> EvaluateEligibilityAsync(
        Guid merchantId,
        string transactionRefOrId,
        long refundAmountMinorUnits,
        CancellationToken cancellationToken = default);

    Task EnforceVelocityLimitAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);

    Task RecordSuccessfulRefundVelocityAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);
}

