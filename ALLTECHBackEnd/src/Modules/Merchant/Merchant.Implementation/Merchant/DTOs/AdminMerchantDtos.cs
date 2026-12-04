using System.ComponentModel.DataAnnotations;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Infrastructure.Enums;

namespace AllTech.Merchants.Implementation.DTOs;

// MR-01: List & Paging
public sealed record AdminMerchantListQuery(
    string? Search = null,
    MerchantStatus? Status = null,
    MerchantRiskTier? RiskTier = null,
    MerchantKybState? KybState = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int Page = 1,
    int PageSize = 20,
    string? SortBy = "createdAt",
    string? SortDirection = "desc");

public sealed record AdminMerchantListItemDto(
    Guid Id,
    string Name,
    string? LegalName,
    string? TradingName,
    string? Tin,
    string? SupportPhone,
    string? SupportEmail,
    MerchantStatus Status,
    MerchantRiskTier RiskTier,
    MerchantKybState KybState,
    LegalEntityType LegalEntityType,
    string? RegistrationNumber,
    string? BusinessSector,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record AdminPagedResult<T>(
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    IReadOnlyList<T> Items);

// MR-02: Profile & Hierarchy
public sealed record AdminMerchantProfileDto(
    Guid Id,
    string Name,
    string? LegalName,
    string? TradingName,
    string? Tin,
    MerchantStatus Status,
    MerchantRiskTier RiskTier,
    LegalEntityType LegalEntityType,
    string? RegistrationNumber,
    string? BusinessSector,
    string? PhysicalAddress,
    string? Website,
    string DefaultCurrency,
    string Country,
    string SettlementCurrency,
    string? MaskedSupportPhone,
    string? MaskedSupportEmail,
    AdminMerchantHierarchyDto Hierarchy,
    DateTime CreatedAtUtc,
    DateTime? ActivatedAtUtc,
    DateTime? SuspendedAtUtc,
    DateTime? ClosedAtUtc);

public sealed record AdminMerchantHierarchyDto(
    Guid? ParentMerchantId,
    string? ParentMerchantName,
    IReadOnlyList<AdminMerchantHierarchyItemDto> ChildMerchants);

public sealed record AdminMerchantHierarchyItemDto(
    Guid Id,
    string Name,
    MerchantStatus Status,
    MerchantHierarchyRelationship Relationship);

// MR-03: Review Aggregate
public sealed record AdminMerchantReviewDetailDto(
    Guid MerchantId,
    AdminMerchantBusinessInfoDto BusinessInfo,
    IReadOnlyList<AdminBeneficialOwnerDto> BeneficialOwners,
    IReadOnlyList<AdminRepresentativeDto> Representatives,
    AdminMaskedSettlementAccountDto? SettlementAccount,
    MerchantKybChecklistDto Checklist,
    IReadOnlyList<AdminReviewNoteDto> Notes,
    MerchantStatus CurrentStatus,
    MerchantApplicationStatus? CurrentApplicationStatus);

public sealed record AdminMerchantBusinessInfoDto(
    string LegalName,
    string? TradingName,
    string? Tin,
    string? RegistrationNumber,
    string? BusinessSector,
    string? PhysicalAddress,
    string? Website,
    LegalEntityType LegalEntityType,
    MerchantStatus Status,
    MerchantRiskTier RiskTier);

public sealed record AdminBeneficialOwnerDto(
    Guid Id,
    string FullName,
    decimal? OwnershipPercentage,
    string? Nationality,
    string? IdType,
    DateTime? DateOfBirth,
    bool IsPep,
    DateTime? PepCheckedAtUtc);

public sealed record AdminRepresentativeDto(
    Guid UserId,
    string FullName,
    string MaskedEmail,
    string MaskedPhone,
    MerchantUserStatus Status);

public sealed record AdminMaskedSettlementAccountDto(
    Guid Id,
    string ProviderCode,
    string MaskedAccountNumber,
    string AccountHolderName,
    string Currency,
    SettlementAccountStatus Status,
    DateTime? VerifiedAtUtc,
    string? BankName = null,
    string? ProviderName = null);

// MR-04: Documents Metadata
public sealed record AdminMerchantDocumentDto(
    Guid Id,
    Guid MerchantId,
    string DocumentType,
    string DocumentTitle,
    string? FileName,
    long FileSizeBytes,
    string? MimeType,
    MerchantDocumentStatus Status,
    string ScanStatus,
    DateTime? ExpiresAtUtc,
    DateTime UploadedAtUtc,
    DateTime? ReviewedAtUtc,
    string? RejectionReason,
    string? Remark);

// MR-05: Signed Access Link
public sealed record AdminDocumentAccessLinkDto(
    string Url,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds);

// MR-06: Verification Request
public sealed record AdminVerifyDocumentRequest(
    [param: Required] DocumentVerificationVerdict Verdict,
    string? Reason = null,
    DateTime? ExpiresAtUtc = null);

// MR-07: Review Notes
public sealed record AdminAddReviewNoteRequest(
    [param: Required, StringLength(2000, MinimumLength = 3)] string Notes);

public sealed record AdminReviewNoteDto(
    Guid Id,
    Guid MerchantId,
    Guid? ReviewerUserId,
    string? ReviewerEmail,
    ComplianceReviewType ReviewType,
    string Notes,
    DateTime CreatedAtUtc);

// MR-08: Decision & State Machine
public sealed record AdminReviewDecisionRequest(
    [param: Required, StringLength(1000, MinimumLength = 3)] string Reason);

public sealed record AdminMerchantDecisionResultDto(
    Guid MerchantId,
    MerchantStatus OldStatus,
    MerchantStatus NewStatus,
    string? Reason,
    DateTime DecidedAtUtc,
    string? ReviewerEmail);


// Staff Merchant Users
public sealed record AdminStaffMerchantUserDto(
    Guid Id,
    Guid MerchantId,
    string? FullName,
    string Role,
    string Status,
    string MaskedEmail,
    string MaskedPhone);

// Merchant History
public sealed record MerchantHistoryItemDto(
    Guid Id,
    Guid MerchantId,
    string Action,
    string Actor,
    string? Detail,
    DateTime AtUtc);

// Merchant Integration
public sealed record MerchantIntegrationListQuery(
    Guid? MerchantId = null,
    string? Search = null,
    string? IntegrationType = null,
    MerchantStatus? Status = null,
    MerchantIntegrationStatus? IntegrationStatus = null,
    AppEnvironment? Environment = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null,
    int Page = 1,
    int PageSize = 20,
    string? SortBy = "createdAt",
    string? SortDirection = "desc");

public sealed record MerchantIntegrationListItemDto(
    Guid Id,
    Guid MerchantId,
    string MerchantName,
    string DisplayName,
    string IntegrationType,
    MerchantIntegrationStatus Status,
    AppEnvironment Environment,
    string? WebhookUrl,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

public sealed record MerchantIntegrationKeyDto(
    string Name,
    string Value,
    string Kind);

public sealed record MerchantIntegrationWebhookDto(
    string? Url,
    string? Status,
    DateTime? LastDeliveryAtUtc,
    string? LastDeliveryResult);

public sealed record MerchantIntegrationInfoDto(
    IReadOnlyList<MerchantIntegrationKeyDto> Keys,
    MerchantIntegrationWebhookDto? Webhook);

// Merchant Risk Flags
public sealed record MerchantRiskFlagDto(
    string Code,
    string Label,
    string Severity);

// Internal Metrics
public sealed record InternalMerchantCountsDto(
    DateTime AsOf,
    string Source,
    int ActiveMerchants,
    int PendingReviews,
    int PendingApprovals);

// Internal Status Request
public sealed record InternalUpdateMerchantStatusRequest(
    string? Status,
    string? Action,
    string? Reason,
    Guid? ChangedBy,
    string? ReviewerEmail);

// Internal Settings Request
public sealed record InternalUpdateMerchantSettingsRequest(
    Guid? MerchantId,
    int? Version,
    decimal MaxPerTransaction,
    decimal DailyLimit,
    List<string>? AllowedCurrencies,
    List<string>? EnabledPaymentMethods,
    string? FeePlanCode,
    string? FeePlanName,
    DateTime? EffectiveFromUtc,
    string? Reason);

// Internal Settlement Account Request
public sealed record InternalChangeSettlementAccountRequest(
    string? ProviderCode,
    string AccountNumber,
    string AccountHolderName,
    string? Currency,
    string? Reason,
    Guid? ChangedByUserId,
    string? BankName = null)
{
    public string EffectiveProviderCode => !string.IsNullOrWhiteSpace(ProviderCode) ? ProviderCode.Trim() : (BankName?.Trim() ?? string.Empty);
}

public sealed record InternalOperationResultDto(
    Guid MerchantId,
    string Status,
    string OwnerVersion,
    object? Data = null);
