namespace AllTech.Payments.Implementation.DTOs;

public record MerchantCustomerListQuery(
    Guid MerchantId,
    string? Search,
    string? SortBy,
    string? SortDir,
    int Page = 1,
    int PageSize = 20);

public record MerchantCustomerListItemDto
{
    public Guid Id { get; init; }
    public Guid MerchantId { get; init; }
    public string? Name { get; init; }
    public string? MaskedEmail { get; init; }
    public string? MaskedPhone { get; init; }
    public int TransactionCount { get; init; }
    public long TotalAmount { get; init; }
    public string Currency { get; init; } = "ETB";
    public DateTime? LastTransactionAtUtc { get; init; }
}
