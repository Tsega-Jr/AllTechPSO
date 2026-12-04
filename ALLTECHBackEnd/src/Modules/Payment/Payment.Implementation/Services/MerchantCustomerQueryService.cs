using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class MerchantCustomerQueryService(PaymentDbContext dbContext) : IMerchantCustomerQueryService
{
    public async Task<PagedResult<MerchantCustomerListItemDto>> ListCustomersAsync(
        MerchantCustomerListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var grouped =
            from customer in dbContext.Customers.AsNoTracking()
            where customer.MerchantId == query.MerchantId && customer.DeletedAt == null
            join intent in dbContext.PaymentIntents.AsNoTracking()
                    .Where(i => i.MerchantId == query.MerchantId && i.CustomerId != null)
                on (Guid?)customer.Id equals intent.CustomerId
                into intentGroup
            where intentGroup.Any()
            select new
            {
                customer.Id,
                customer.MerchantId,
                customer.Name,
                customer.Email,
                customer.Phone,
                TransactionCount = intentGroup.Count(),
                TotalAmount = intentGroup.Sum(i => i.Amount),
                Currency = intentGroup.Max(i => i.Currency) ?? "ETB",
                LastTransactionAtUtc = intentGroup.Max(i => (DateTime?)i.CreatedAtUtc)
            };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLower();
            grouped = grouped.Where(c =>
                (c.Name != null && c.Name.ToLower().Contains(term)) ||
                (c.Email != null && c.Email.ToLower().Contains(term)) ||
                (c.Phone != null && c.Phone.ToLower().Contains(term)));
        }

        var sortBy = (query.SortBy ?? "recent").Trim().ToLowerInvariant();
        var ascending = string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase);

        grouped = sortBy switch
        {
            "name" => ascending
                ? grouped.OrderBy(c => c.Name).ThenByDescending(c => c.LastTransactionAtUtc)
                : grouped.OrderByDescending(c => c.Name).ThenByDescending(c => c.LastTransactionAtUtc),
            "transactions" or "transactioncount" => ascending
                ? grouped.OrderBy(c => c.TransactionCount).ThenByDescending(c => c.LastTransactionAtUtc)
                : grouped.OrderByDescending(c => c.TransactionCount).ThenByDescending(c => c.LastTransactionAtUtc),
            _ => ascending
                ? grouped.OrderBy(c => c.LastTransactionAtUtc).ThenBy(c => c.Name)
                : grouped.OrderByDescending(c => c.LastTransactionAtUtc).ThenBy(c => c.Name)
        };

        var totalCount = await grouped.CountAsync(cancellationToken);

        var items = await grouped
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var mapped = items.Select(c => new MerchantCustomerListItemDto
        {
            Id = c.Id,
            MerchantId = c.MerchantId,
            Name = c.Name,
            MaskedEmail = ContactMasking.MaskEmail(c.Email),
            MaskedPhone = ContactMasking.MaskPhone(c.Phone),
            TransactionCount = c.TransactionCount,
            TotalAmount = c.TotalAmount,
            Currency = string.IsNullOrWhiteSpace(c.Currency) ? "ETB" : c.Currency,
            LastTransactionAtUtc = c.LastTransactionAtUtc
        }).ToList();

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResult<MerchantCustomerListItemDto>(page, pageSize, totalCount, totalPages, mapped);
    }
}
