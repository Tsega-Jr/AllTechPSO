using AllTech.Shared.Models;

namespace AllTech.Payments.Infrastructure.Models;

public class Customer : BaseEntity
{
    public Guid MerchantId { get; set; }
    public string? ExternalRef { get; set; }
    public string? Email { get; set; }
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string Metadata { get; set; } = "{}";
    public DateTime? DeletedAt { get; set; }
}

public class PaymentMethod : BaseEntity
{
    public Guid MerchantId { get; set; }
    public Guid? CustomerId { get; set; }
    /// <summary>card | bank_account | wallet | qr | other</summary>
    public string Type { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string ProviderToken { get; set; } = string.Empty;
    public string? Fingerprint { get; set; }
    public string? Last4 { get; set; }
    public string? Phone { get; set; }
    public string? Brand { get; set; }
    public short? ExpMonth { get; set; }
    public short? ExpYear { get; set; }
    public string? Funding { get; set; }
    public string? IssuerCountry { get; set; }
    public string? BankName { get; set; }
    public string? AccountType { get; set; }
    public string? WalletProvider { get; set; }
    public string? Country { get; set; }
    public bool IsDefault { get; set; }
    /// <summary>active | suspended | expired | revoked</summary>
    public string Status { get; set; } = "active";
    public string Metadata { get; set; } = "{}";
    public DateTime? DeletedAt { get; set; }
}
