using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record RiskEvaluationRequestDto(
    Guid MerchantId,
    long Amount,
    string Currency,
    string? ClientIp = null,
    string? CustomerPhone = null,
    string? CustomerEmail = null,
    string? PaymentMethod = null);

public record RiskEvaluationResultDto(
    bool Allowed,
    int RiskScore,
    string Action,
    string? Reason,
    IReadOnlyList<string> TriggeredRules);

public record CreateRiskRuleRequestDto(
    string Name,
    string? Description,
    string RuleType,
    string Action,
    int Priority = 100,
    Guid? MerchantId = null,
    int? MaxAttempts = null,
    int? WindowSeconds = null,
    long? MaxAmount = null);

public record RiskRuleDto(
    Guid Id,
    string Name,
    string? Description,
    string RuleType,
    string Status,
    int Priority,
    string Action,
    string Conditions,
    Guid? MerchantId,
    DateTime CreatedAtUtc);

public record VelocityCounterDto(
    Guid Id,
    Guid MerchantId,
    string CounterKey,
    DateTime WindowStart,
    int WindowSeconds,
    int CountValue,
    long AmountValue);

public interface IRiskService
{
    Task<RiskEvaluationResultDto> EvaluatePaymentRiskAsync(
        RiskEvaluationRequestDto request,
        CancellationToken cancellationToken = default);

    Task RecordVelocityAsync(
        Guid merchantId,
        string? clientIp,
        string? phone,
        long amount,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RiskRuleDto>> GetRiskRulesAsync(
        Guid? merchantId = null,
        CancellationToken cancellationToken = default);

    Task<RiskRuleDto> CreateRiskRuleAsync(
        CreateRiskRuleRequestDto request,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<VelocityCounterDto>> GetVelocityCountersAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);
}
