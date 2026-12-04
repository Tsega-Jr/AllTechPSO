using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

/// <summary>
/// Service interface powering Admin Read and Review APIs (MR-01 to MR-08),
/// Staff lifecycle operations, and Admin-to-Merchant internal contracts.
/// Enforces domain validation, state machine integrity, PII masking, and immutable audit logs.
/// </summary>
public interface IMerchantAdminService
{
    // MR-01
    Task<AdminPagedResult<AdminMerchantListItemDto>> ListMerchantsAsync(
        AdminMerchantListQuery query,
        CancellationToken cancellationToken = default);

    // MR-02
    Task<AdminMerchantProfileDto> GetMerchantProfileAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    // MR-03
    Task<AdminMerchantReviewDetailDto> GetMerchantReviewAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    // MR-04
    Task<IReadOnlyList<AdminMerchantDocumentDto>> ListMerchantDocumentsAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);

    // MR-05
    Task<AdminDocumentAccessLinkDto> CreateDocumentAccessLinkAsync(
        Guid merchantId,
        Guid documentId,
        Guid actorId,
        string? actorEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-05 file streaming
    Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentWithTokenAsync(
        Guid merchantId,
        Guid documentId,
        string token,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-06
    Task<AdminMerchantDocumentDto> VerifyDocumentAsync(
        Guid merchantId,
        Guid documentId,
        AdminVerifyDocumentRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-07
    Task<AdminReviewNoteDto> AddReviewNoteAsync(
        Guid merchantId,
        AdminAddReviewNoteRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-08: Start review
    Task<AdminMerchantDecisionResultDto> StartReviewAsync(
        Guid merchantId,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-08: Request info
    Task<AdminMerchantDecisionResultDto> RequestInformationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-08: Approve
    Task<AdminMerchantDecisionResultDto> ApproveApplicationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // MR-08: Reject
    Task<AdminMerchantDecisionResultDto> RejectApplicationAsync(
        Guid merchantId,
        AdminReviewDecisionRequest request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // Phase 2 A: Merchant users
    Task<IReadOnlyList<AdminStaffMerchantUserDto>> GetMerchantUsersAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);

    // Phase 2 E: Merchant lifecycle actions
    Task<AdminMerchantDecisionResultDto> SuspendMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<AdminMerchantDecisionResultDto> ReinstateMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<AdminMerchantDecisionResultDto> RestrictMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    Task<AdminMerchantDecisionResultDto> CloseMerchantAsync(
        Guid merchantId,
        AdminReviewDecisionRequest? request,
        Guid reviewerUserId,
        string? reviewerEmail,
        string? ipAddress,
        CancellationToken cancellationToken = default);

    // Phase 3: Internal contracts
    Task<InternalMerchantCountsDto> GetInternalMetricsAsync(
        CancellationToken cancellationToken = default);

    Task<InternalOperationResultDto> UpdateStatusInternalAsync(
        Guid merchantId,
        InternalUpdateMerchantStatusRequest request,
        CancellationToken cancellationToken = default);

    Task<InternalOperationResultDto> UpdateSettingsInternalAsync(
        Guid merchantId,
        InternalUpdateMerchantSettingsRequest request,
        CancellationToken cancellationToken = default);

    Task<InternalOperationResultDto> ChangeSettlementAccountInternalAsync(
        Guid merchantId,
        InternalChangeSettlementAccountRequest request,
        CancellationToken cancellationToken = default);
}
