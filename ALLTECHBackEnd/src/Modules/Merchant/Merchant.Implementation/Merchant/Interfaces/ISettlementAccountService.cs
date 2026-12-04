using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

public interface ISettlementAccountService
{
    
    Task<SettlementAccountDto?> GetAsync(Guid userId, CancellationToken cancellationToken = default);


    Task<SettlementAccountDto> UpdateAsync(
        Guid userId,
        UpsertSettlementAccountRequest request,
        CancellationToken cancellationToken = default);
}
