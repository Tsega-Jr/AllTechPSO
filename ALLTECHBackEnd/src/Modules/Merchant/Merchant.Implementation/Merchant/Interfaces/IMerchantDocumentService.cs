using Microsoft.AspNetCore.Http;
using AllTech.Merchants.Implementation.DTOs;

namespace AllTech.Merchants.Implementation.Interfaces;

public interface IMerchantDocumentService
{
    /// <summary>
    /// Retrieves the KYB verification checklist and mandatory document status based on merchant legal entity.
    /// </summary>
    Task<MerchantKybChecklistDto> GetChecklistAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<bool> CanAccessLiveModeAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the KYB verification checklist for a specific merchant (staff/compliance view).
    /// </summary>
    Task<MerchantKybChecklistDto> GetChecklistByMerchantIdAsync(Guid merchantId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all documents uploaded by the current merchant.
    /// </summary>
    Task<IReadOnlyList<MerchantDocumentDto>> ListDocumentsAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads and attaches a compliance document to the merchant's onboarding application.
    /// </summary>
    Task<MerchantDocumentDto> UploadDocumentAsync(
        Guid userId,
        string documentType,
        IFormFile file,
        string? remark,
        DateTime? expiresAtUtc,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Securely opens a read stream for the document after validating merchant access.
    /// </summary>
    Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentAsync(
        Guid userId,
        Guid documentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a pending or rejected document.
    /// </summary>
    Task DeleteDocumentAsync(Guid userId, Guid documentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Staff/compliance view of all documents for a given merchant.
    /// </summary>
    Task<IReadOnlyList<MerchantDocumentDto>> ListMerchantDocumentsForStaffAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Securely opens a read stream for a merchant's document for staff/compliance review.
    /// </summary>
    Task<(Stream Stream, string ContentType, string FileName)> DownloadDocumentForStaffAsync(
        Guid merchantId,
        Guid documentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Staff/compliance action to verify, reject or remediate a merchant document.
    /// </summary>
    Task<MerchantDocumentDto> ReviewDocumentAsync(
        Guid merchantId,
        Guid documentId,
        ReviewMerchantDocumentRequest request,
        Guid reviewerUserId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the configurable document requirements rules (ready for Admin Portal configuration).
    /// </summary>
    Task<IReadOnlyList<KybDocumentRequirementConfigDto>> GetConfiguredRequirementsAsync(
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates the configurable document requirements rules from Admin Portal.
    /// </summary>
    Task<IReadOnlyList<KybDocumentRequirementConfigDto>> UpdateConfiguredRequirementsAsync(
        UpdateKybDocumentRequirementsRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves active merchant document types configured in the Admin module.
    /// </summary>
    Task<IReadOnlyList<MerchantDocumentTypeInfoDto>> GetDocumentTypesAsync(
        CancellationToken cancellationToken = default);
}
