using System;
using System.Threading;
using System.Threading.Tasks;

namespace AllTech.Payments.Implementation.Interfaces;

public record FeeCalculationResult(
    long GrossAmount,
    long FeeAmount,
    long NetAmount,
    string FeePlanName,
    int PercentageBps,
    long FixedAmount);

public interface IFeeCalculatorService
{
    Task<FeeCalculationResult> CalculateFeeAsync(
        Guid merchantId,
        long amountMinorUnits,
        string paymentMethod,
        string currency = "ETB",
        CancellationToken cancellationToken = default);
}
