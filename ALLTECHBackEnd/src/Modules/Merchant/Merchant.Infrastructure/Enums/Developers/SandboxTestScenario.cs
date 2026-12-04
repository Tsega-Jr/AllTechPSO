namespace AllTech.Merchants.Infrastructure.Enums.Developers;

public enum SandboxTestScenario
{
    Success = 0,
    Failed = 1,
    Pending = 2,
    Cancelled = 3,
    Expired = 4,
    Timeout = 5,
    WebhookFailure = 6,
    RefundSuccess = 7,
    RefundFailed = 8
}