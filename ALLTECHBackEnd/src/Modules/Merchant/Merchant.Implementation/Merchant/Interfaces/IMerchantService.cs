using AllTech.Shared.Http;
using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

public interface IMerchantService
{
    Task<IReadOnlyList<MerchantDto>> ListAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MerchantDto>> ListAsync(Guid? userId, CancellationToken cancellationToken = default);
    Task<MerchantDto?> GetCurrentAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<MerchantDetailDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<MerchantDto> ApplyAsync(ApplyMerchantRequest request, CancellationToken cancellationToken = default);
    Task<MerchantDto> UpdateApplicationAsync(Guid userId, UpdateMerchantApplicationRequest request, CancellationToken cancellationToken = default);
    Task<MerchantDto> UpdateContactInfoAsync(Guid userId, string? actorEmail, string? ipAddress, UpdateMerchantContactRequest request, CancellationToken cancellationToken = default);
    Task<PagedResult<MerchantAuditLogDto>> GetAuditLogsAsync(Guid userId, int page = 1, CancellationToken cancellationToken = default);
    Task<MerchantPreferencesDto> GetPreferencesAsync(Guid userId, CancellationToken cancellationToken = default);
    Task<MerchantPreferencesDto> UpdatePreferencesAsync(Guid userId, MerchantPreferencesDto preferences, CancellationToken cancellationToken = default);
    Task<PingTestResultDto> TestPingUrlAsync(string url, string httpMethod = "POST", CancellationToken cancellationToken = default);
    Task<TransactionInquiryResponseDto> InquireTransactionAsync(Guid userId, string transactionId, CancellationToken cancellationToken = default);

    // Phase 2 B: Merchant history
    Task<IReadOnlyList<MerchantHistoryItemDto>> GetMerchantHistoryAsync(Guid merchantId, CancellationToken cancellationToken = default);

    // Phase 2 C: Merchant integration
    Task<PagedResult<MerchantIntegrationListItemDto>> ListMerchantIntegrationsAsync(MerchantIntegrationListQuery query, CancellationToken cancellationToken = default);
    Task<MerchantIntegrationInfoDto> GetMerchantIntegrationAsync(Guid merchantId, CancellationToken cancellationToken = default);

    // Phase 2 D: Merchant risk flags
    Task<IReadOnlyList<MerchantRiskFlagDto>> GetMerchantRiskFlagsAsync(Guid merchantId, CancellationToken cancellationToken = default);
}
