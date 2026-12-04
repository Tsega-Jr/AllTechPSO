namespace AllTech.Payments.Infrastructure.Enums;

public enum PaymentIntentStatus
{
    Created = 1,
    Pending = 2,
    Processing = 3,
    Success = 4,
    Failed = 5,
    Expired = 6,
    Cancelled = 7
}
