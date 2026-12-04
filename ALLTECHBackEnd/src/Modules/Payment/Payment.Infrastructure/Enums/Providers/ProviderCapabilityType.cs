namespace AllTech.Payments.Infrastructure.Enums.Providers;

public enum ProviderCapabilityType
{
    Payment = 0,
    PaymentStatusQuery = 1,
    Refund = 2,
    Webhook = 3,
    Payout = 4,
    BalanceQuery = 5
}