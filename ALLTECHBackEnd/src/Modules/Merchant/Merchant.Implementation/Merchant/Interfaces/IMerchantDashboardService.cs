using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

public interface IMerchantDashboardService
{
    Task<MerchantDashboardResponse> GetDashboardAsync(Guid tenantUserId, CancellationToken cancellationToken = default);
}
