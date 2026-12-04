using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class PaymentToken : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? CustomerId { get; set; }
    public Guid? PaymentMethodId { get; set; }
    public string Token { get; set; } = string.Empty;
    /// <summary>card | network | bank | wallet</summary>
    public string TokenType { get; set; } = "card";
    /// <summary>active | suspended | revoked | expired</summary>
    public string Status { get; set; } = "active";
    public DateTime? ExpiresAt { get; set; }
    public string Metadata { get; set; } = "{}";
}

public class NetworkToken : BaseEntity
{
    public Guid PaymentMethodId { get; set; }
    public string Scheme { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public short? TokenExpMonth { get; set; }
    public short? TokenExpYear { get; set; }
    public string? TokenRequestorId { get; set; }
    public string Status { get; set; } = "active";
}
