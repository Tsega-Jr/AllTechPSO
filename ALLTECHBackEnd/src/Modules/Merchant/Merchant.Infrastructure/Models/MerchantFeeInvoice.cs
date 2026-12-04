namespace AllTech.Merchants.Infrastructure.Models;

/// <summary>
/// Sequential statutory tax/VAT invoices for merchants.
/// </summary>
public class MerchantFeeInvoice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string InvoiceNumber { get; set; } = string.Empty;
    public Guid MerchantId { get; set; }
    public Guid? SettlementBatchId { get; set; }
    public long FeeAmount { get; set; }
    public long VatAmount { get; set; }
    public long TotalAmount { get; set; }
    public string Currency { get; set; } = "ETB";
    public string Status { get; set; } = "issued";
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;

    public Merchant? Merchant { get; set; }
}
