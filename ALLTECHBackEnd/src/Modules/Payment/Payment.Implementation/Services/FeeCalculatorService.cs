using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;

namespace AllTech.Payments.Implementation.Services;

public class FeeCalculatorService : IFeeCalculatorService
{
    private const int DefaultPercentageBps = 150; // 1.5%
    private const long DefaultFixedFee = 0;       // 0 ETB
    private const long DefaultMinFee = 100;       // 1.00 ETB min cap
    private const long DefaultMaxFee = 10000;     // 100.00 ETB max cap

    private readonly PaymentDbContext _dbContext;

    public FeeCalculatorService(PaymentDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<FeeCalculationResult> CalculateFeeAsync(
        Guid merchantId,
        long amountMinorUnits,
        string paymentMethod,
        string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        if (amountMinorUnits <= 0)
        {
            return new FeeCalculationResult(0, 0, 0, "Zero Amount", 0, 0);
        }

        var now = DateTime.UtcNow;
        var assignment = await _dbContext.MerchantFeeAssignments
            .AsNoTracking()
            .FirstOrDefaultAsync(a => a.MerchantId == merchantId &&
                                      a.EffectiveFrom <= now &&
                                      (!a.EffectiveTo.HasValue || a.EffectiveTo.Value >= now),
                                 cancellationToken);

        if (assignment == null)
        {
            return ApplyDefaultFee(amountMinorUnits);
        }

        var rule = await FindMatchingFeeRuleAsync(assignment.FeePlanId, paymentMethod, currency, now, cancellationToken);
        if (rule == null)
        {
            return ApplyDefaultFee(amountMinorUnits);
        }

        return ComputeFee(amountMinorUnits, rule.Name, rule.PercentageBps ?? DefaultPercentageBps, rule.FixedAmount ?? 0, rule.MinFee, rule.MaxFee);
    }

    private async Task<Infrastructure.Models.FeeRule?> FindMatchingFeeRuleAsync(
        Guid feePlanId,
        string paymentMethod,
        string currency,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var rules = await _dbContext.FeeRules
            .AsNoTracking()
            .Where(r => r.FeePlanId == feePlanId &&
                        r.EffectiveFrom <= now &&
                        (!r.EffectiveTo.HasValue || r.EffectiveTo.Value >= now))
            .ToListAsync(cancellationToken);

        return rules.FirstOrDefault(r => string.Equals(r.PaymentMethod, paymentMethod, StringComparison.OrdinalIgnoreCase))
            ?? rules.FirstOrDefault(r => string.IsNullOrWhiteSpace(r.PaymentMethod));
    }

    private static FeeCalculationResult ComputeFee(
        long amount,
        string planName,
        int percentageBps,
        long fixedFee,
        long? minFee,
        long? maxFee)
    {
        long fee = (amount * percentageBps) / 10000 + fixedFee;

        if (minFee.HasValue && fee < minFee.Value) fee = minFee.Value;
        if (maxFee.HasValue && fee > maxFee.Value) fee = maxFee.Value;
        if (fee > amount) fee = amount;

        long netAmount = amount - fee;
        return new FeeCalculationResult(amount, fee, netAmount, planName, percentageBps, fixedFee);
    }

    private static FeeCalculationResult ApplyDefaultFee(long amount)
    {
        return ComputeFee(amount, "Standard Tier (1.5%)", DefaultPercentageBps, DefaultFixedFee, DefaultMinFee, DefaultMaxFee);
    }
}
