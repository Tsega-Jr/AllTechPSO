using System.ComponentModel.DataAnnotations;
using AllTech.Merchants.Infrastructure.Enums;

namespace AllTech.Merchants.Implementation.DTOs;

public static class MerchantDocumentTypes
{
    public const string TinCertificate = "TinCertificate";
    public const string BusinessLicense = "BusinessLicense";
    public const string CommercialRegistration = "CommercialRegistration";

    public static string GetTitle(string documentType) => documentType switch
    {
        TinCertificate => "TIN Registration Certificate / TIN Number",
        BusinessLicense => "Principal Business License",
        CommercialRegistration => "Commercial Registration Certificate",
        _ => documentType
    };

    public static string GetDescription(string documentType) => documentType switch
    {
        TinCertificate => "TaAllTecher Identification Number (TIN) certificate issued by the Ministry of Revenues.",
        BusinessLicense => "Current, renewed commercial license for the active fiscal year.",
        CommercialRegistration => "Official registration certificate issued by the Ministry of Trade & Regional Integration.",
        _ => "Regulatory verification and KYB compliance attachment."
    };
}

public sealed record MerchantDocumentDto(
    Guid Id,
    Guid MerchantId,
    Guid? ApplicationId,
    string DocumentType,
    string DocumentTitle,
    string? FileName,
    long FileSizeBytes,
    string? MimeType,
    MerchantDocumentStatus Status,
    DateTime? VerifiedAtUtc,
    DateTime? ExpiresAtUtc,
    string? Remark,
    DateTime CreatedAtUtc,
    string? DownloadUrl = null);

public sealed record MerchantDocumentRequirementItemDto(
    string DocumentType,
    string Title,
    string Description,
    bool IsMandatory,
    MerchantDocumentDto? ExistingDocument,
    IReadOnlyList<string>? AllowedExtensions = null,
    IReadOnlyList<string>? AllowedMimeTypes = null,
    long MaxFileSizeBytes = 10 * 1024 * 1024);

public sealed record MerchantKybChecklistDto(
    Guid MerchantId,
    LegalEntityType LegalEntityType,
    MerchantStatus VerificationStatus,
    int TotalRequired,
    int UploadedCount,
    int VerifiedCount,
    bool CanSubmitForVerification,
    IReadOnlyList<MerchantDocumentRequirementItemDto> Requirements,
    IReadOnlyList<MerchantDocumentDto> AdditionalDocuments);

public record UploadMerchantDocumentMetadata(
    [param: Required, StringLength(64)] string DocumentType,
    [param: StringLength(1000)] string? Remark = null,
    DateTime? ExpiresAtUtc = null);

public record ReviewMerchantDocumentRequest(
    [param: Required] MerchantDocumentStatus Status,
    [param: StringLength(1000)] string? Remark = null,
    DateTime? ExpiresAtUtc = null);

public sealed record KybDocumentRequirementConfigDto(
    string DocumentType,
    string Title,
    string Description,
    bool IsMandatory,
    bool IsActive = true,
    int DisplayOrder = 0);

public record UpdateKybDocumentRequirementsRequest(
    [param: Required] IReadOnlyList<KybDocumentRequirementConfigDto> Requirements);

public sealed record MerchantDocumentTypeInfoDto(
    string Code,
    string Name,
    string? Description,
    IReadOnlyList<string>? AllowedExtensions,
    IReadOnlyList<string>? AllowedMimeTypes,
    long MaxFileSizeBytes,
    bool IsRequired);
