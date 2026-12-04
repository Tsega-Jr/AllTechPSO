using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class Subscription : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid CustomerId { get; set; }
    public Guid? PaymentMethodId { get; set; }
    /// <summary>card_on_file | mandate | push_required</summary>
    public string AuthorizationModel { get; set; } = "card_on_file";
    /// <summary>trialing | active | past_due | paused | canceled | expired</summary>
    public string Status { get; set; } = "active";
    public long Amount { get; set; }
    public string Currency { get; set; } = "ETB";
    /// <summary>day | week | month | year</summary>
    public string IntervalUnit { get; set; } = "month";
    public int IntervalCount { get; set; } = 1;
}

public class QrCode : BaseEntity
{
    public Guid MerchantId { get; set; }
    /// <summary>static | dynamic</summary>
    public string QrType { get; set; } = "dynamic";
    public string Payload { get; set; } = string.Empty;
    public string Status { get; set; } = "active";
    public DateTime? ExpiresAt { get; set; }
}
