using AllTech.Payments.Implementation.DTOs;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Interfaces;

public interface IMerchantCustomerQueryService
{
    Task<PagedResult<MerchantCustomerListItemDto>> ListCustomersAsync(
        MerchantCustomerListQuery query,
        CancellationToken cancellationToken = default);
}
