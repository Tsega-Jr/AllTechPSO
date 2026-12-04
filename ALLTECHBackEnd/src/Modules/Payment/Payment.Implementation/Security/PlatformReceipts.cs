namespace AllTech.Payments.Implementation.Security;

/// <summary>
/// ALL-Tech Payment does not send receipts by default: the merchant renders its own from the signed webhook.
/// AllTech_SEND_PLATFORM_RECEIPTS=true turns the platform email and SMS receipts back on, for both
/// automatic sends and manual resends.
/// </summary>
public static class PlatformReceipts
{
    public static bool Enabled() =>
        string.Equals(Environment.GetEnvironmentVariable("AllTech_SEND_PLATFORM_RECEIPTS"), "true", StringComparison.OrdinalIgnoreCase);
}
