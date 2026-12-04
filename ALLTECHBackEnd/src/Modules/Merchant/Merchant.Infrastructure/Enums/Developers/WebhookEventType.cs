namespace AllTech.Merchants.Infrastructure.Enums.Developers;

public enum WebhookEventType
{
    PaymentCreated = 0,
    PaymentPending = 1,
    PaymentSucceeded = 2,
    PaymentFailed = 3,
    PaymentCancelled = 4,
    RefundCreated = 5,
    RefundSucceeded = 6,
    RefundFailed = 7,
    RefundCompleted = 8,
    SettlementPaid = 9,
    PaymentExpired = 10
}