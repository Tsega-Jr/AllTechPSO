using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Services;

public class RiskService : IRiskService
{
    private const int DefaultIpWindowSeconds = 300;
    private const int DefaultIpMaxAttempts = 10;
    private const int DefaultPhoneWindowSeconds = 600;
    private const int DefaultPhoneMaxAttempts = 5;
    private const long DefaultMaxAmountMinorUnits = 50_000_000L; // 500,000.00 ETB

    private readonly PaymentDbContext _dbContext;
    private readonly ILogger<RiskService> _logger;

    public RiskService(
        PaymentDbContext dbContext,
        ILogger<RiskService> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    public async Task<RiskEvaluationResultDto> EvaluatePaymentRiskAsync(
        RiskEvaluationRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var triggeredRules = new List<string>();
        int riskScore = 0;

        riskScore += EvaluateAmountThreshold(request.Amount, triggeredRules);
        riskScore += await EvaluateIpVelocityAsync(request, triggeredRules, cancellationToken);
        riskScore += await EvaluatePhoneVelocityAsync(request, triggeredRules, cancellationToken);
        riskScore += await EvaluateCustomRulesAsync(request, triggeredRules, cancellationToken);

        bool allowed = riskScore < 80;
        string action = DetermineAction(riskScore);
        string? reason = triggeredRules.Count > 0 ? string.Join("; ", triggeredRules) : null;

        if (!allowed)
        {
            await EmitFraudAlertAsync(request, riskScore, reason, cancellationToken);
        }

        return new RiskEvaluationResultDto(allowed, riskScore, action, reason, triggeredRules);
    }

    public async Task RecordVelocityAsync(
        Guid merchantId,
        string? clientIp,
        string? phone,
        long amount,
        CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(clientIp))
        {
            await IncrementCounterAsync(merchantId, $"ip:{clientIp.Trim()}", DefaultIpWindowSeconds, amount, now, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            await IncrementCounterAsync(merchantId, $"phone:{phone.Trim()}", DefaultPhoneWindowSeconds, amount, now, cancellationToken);
        }

        await IncrementCounterAsync(merchantId, "merchant:overall", 3600, amount, now, cancellationToken);
        await _dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RiskRuleDto>> GetRiskRulesAsync(
        Guid? merchantId = null,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.RiskRules.AsNoTracking();
        if (merchantId.HasValue && merchantId.Value != Guid.Empty)
            query = query.Where(r => r.MerchantId == null || r.MerchantId == merchantId.Value);

        var rules = await query.OrderBy(r => r.Priority).ToListAsync(cancellationToken);
        return rules.Select(MapToRuleDto).ToList();
    }

    public async Task<RiskRuleDto> CreateRiskRuleAsync(
        CreateRiskRuleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException(StatusCodes.Status400BadRequest, "risk.invalid_name", "Rule name is required.");

        var conditions = JsonSerializer.Serialize(new
        {
            maxAttempts = request.MaxAttempts,
            windowSeconds = request.WindowSeconds,
            maxAmount = request.MaxAmount
        });

        var rule = new RiskRule
        {
            Name = request.Name,
            Description = request.Description,
            RuleType = request.RuleType.ToLowerInvariant(),
            Action = request.Action.ToLowerInvariant(),
            Priority = request.Priority,
            Status = "active",
            Conditions = conditions,
            MerchantId = request.MerchantId
        };

        _dbContext.RiskRules.Add(rule);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Created risk rule {RuleName} ({Action}) for merchant {MerchantId}",
            rule.Name, rule.Action, rule.MerchantId);

        return MapToRuleDto(rule);
    }

    public async Task<IReadOnlyList<VelocityCounterDto>> GetVelocityCountersAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTime.UtcNow.AddHours(-1);
        var counters = await _dbContext.VelocityCounters
            .AsNoTracking()
            .Where(c => c.MerchantId == merchantId && c.WindowStart >= cutoff)
            .OrderByDescending(c => c.WindowStart)
            .Take(50)
            .ToListAsync(cancellationToken);

        return counters.Select(c => new VelocityCounterDto(
            c.Id, c.MerchantId, c.CounterKey, c.WindowStart, c.WindowSeconds, c.CountValue, c.AmountValue)).ToList();
    }

    private static int EvaluateAmountThreshold(long amount, List<string> triggered)
    {
        if (amount > DefaultMaxAmountMinorUnits)
        {
            triggered.Add($"Transaction amount exceeds platform limit: {amount}");
            return 90;
        }

        if (amount > DefaultMaxAmountMinorUnits / 2)
        {
            triggered.Add("High-value transaction threshold flagged");
            return 25;
        }

        return 0;
    }

    private async Task<int> EvaluateIpVelocityAsync(
        RiskEvaluationRequestDto req, List<string> triggered, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.ClientIp)) return 0;

        var key = $"ip:{req.ClientIp.Trim()}";
        var cutoff = DateTime.UtcNow.AddSeconds(-DefaultIpWindowSeconds);
        var counter = await _dbContext.VelocityCounters
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CounterKey == key && c.WindowStart >= cutoff, ct);

        if (counter != null && counter.CountValue >= DefaultIpMaxAttempts)
        {
            triggered.Add($"IP rate limit exceeded: {counter.CountValue} attempts in {DefaultIpWindowSeconds}s");
            return 95;
        }

        return 0;
    }

    private async Task<int> EvaluatePhoneVelocityAsync(
        RiskEvaluationRequestDto req, List<string> triggered, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.CustomerPhone)) return 0;

        var key = $"phone:{req.CustomerPhone.Trim()}";
        var cutoff = DateTime.UtcNow.AddSeconds(-DefaultPhoneWindowSeconds);
        var counter = await _dbContext.VelocityCounters
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.CounterKey == key && c.WindowStart >= cutoff, ct);

        if (counter != null && counter.CountValue >= DefaultPhoneMaxAttempts)
        {
            triggered.Add($"Phone attempt velocity exceeded: {counter.CountValue} attempts in {DefaultPhoneWindowSeconds}s");
            return 95;
        }

        return 0;
    }

    private async Task<int> EvaluateCustomRulesAsync(
        RiskEvaluationRequestDto req, List<string> triggered, CancellationToken ct)
    {
        var rules = await _dbContext.RiskRules
            .AsNoTracking()
            .Where(r => r.Status == "active" && (r.MerchantId == null || r.MerchantId == req.MerchantId))
            .OrderBy(r => r.Priority)
            .ToListAsync(ct);

        int increment = 0;
        foreach (var rule in rules)
        {
            if (rule.RuleType == "blocklist_ip" && !string.IsNullOrWhiteSpace(req.ClientIp))
            {
                if (rule.Conditions.Contains(req.ClientIp))
                {
                    increment += 100;
                    triggered.Add($"Client IP matches blocklist rule '{rule.Name}'");
                }
            }
        }

        return increment;
    }

    private async Task IncrementCounterAsync(
        Guid merchantId, string key, int windowSeconds, long amount, DateTime now, CancellationToken ct)
    {
        var cutoff = now.AddSeconds(-windowSeconds);
        var counter = await _dbContext.VelocityCounters
            .FirstOrDefaultAsync(c => c.MerchantId == merchantId && c.CounterKey == key && c.WindowStart >= cutoff, ct);

        if (counter == null)
        {
            _dbContext.VelocityCounters.Add(new VelocityCounter
            {
                MerchantId = merchantId,
                CounterKey = key,
                WindowStart = now,
                WindowSeconds = windowSeconds,
                CountValue = 1,
                AmountValue = amount
            });
        }
        else
        {
            counter.CountValue += 1;
            counter.AmountValue += amount;
            counter.UpdatedAtUtc = now;
        }
    }

    private async Task EmitFraudAlertAsync(
        RiskEvaluationRequestDto req, int riskScore, string? reason, CancellationToken ct)
    {
        _logger.LogWarning("FRAUD ANOMALY DETECTED for merchant {MerchantId}: Score {Score}, Reason: {Reason}",
            req.MerchantId, riskScore, reason);

        try
        {
            var payloadJson = JsonSerializer.Serialize(new
            {
                id = $"evt_{Guid.NewGuid():N}",
                type = "fraud.anomaly_detected",
                createdAt = DateTime.UtcNow,
                data = new
                {
                    merchantId = req.MerchantId,
                    riskScore = riskScore,
                    clientIp = req.ClientIp,
                    phone = req.CustomerPhone,
                    amount = req.Amount,
                    reason = reason,
                    detectedAt = DateTime.UtcNow
                }
            });

            var message = new OutboxMessage
            {
                EventId = $"evt_{Guid.NewGuid():N}",
                EventType = "fraud.anomaly_detected",
                MerchantId = req.MerchantId,
                // Internal fraud alert (risk score, customer IP and phone): there is no receiver for it
                // yet, and it must never go to a merchant URL. Recorded for the admin outbox only.
                TargetUrl = string.Empty,
                PayloadJson = payloadJson,
                Status = "skipped",
                LastError = "Internal security alert: recorded for review, not delivered (no alert receiver is configured).",
                Attempts = 0,
                NextAttemptAtUtc = DateTime.UtcNow,
                CorrelationId = Guid.NewGuid().ToString("N")
            };

            _dbContext.OutboxMessages.Add(message);
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to emit fraud anomaly alert to outbox");
        }
    }

    private static string DetermineAction(int riskScore)
    {
        if (riskScore >= 80) return "decline";
        if (riskScore >= 40) return "review";
        return "approve";
    }

    private static RiskRuleDto MapToRuleDto(RiskRule r) => new(
        r.Id, r.Name, r.Description, r.RuleType, r.Status, r.Priority, r.Action, r.Conditions, r.MerchantId, r.CreatedAtUtc);
}
