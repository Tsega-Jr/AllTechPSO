using System.ComponentModel.DataAnnotations;
using AllTech.Shared.Enums;

namespace AllTech.Admin.Implementation.Interfaces;

public sealed record MerchantSettingsDto(
    Guid Id,
    Guid MerchantId,
    decimal MaxPerTransaction,
    decimal DailyLimit,
    IReadOnlyList<string> AllowedCurrencies,
    IReadOnlyList<string> EnabledPaymentMethods,
    string FeePlanCode,
    string? FeePlanName,
    int Version,
    string Status,
    DateTime EffectiveFromUtc,
    DateTime? EffectiveToUtc,
    Guid? CreatedBy,
    Guid? ApprovedBy,
    DateTime? ApprovedAtUtc,
    Guid? ApprovalRequestId,
    string? ChangeReason,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record SubmitMerchantSettingsRequest(
    [Range(0.01, 1000000000)] decimal MaxPerTransaction,
    [Range(0.01, 1000000000)] decimal DailyLimit,
    [Required] IReadOnlyList<string> AllowedCurrencies,
    [Required] IReadOnlyList<string> EnabledPaymentMethods,
    [Required][StringLength(64)] string FeePlanCode,
    DateTime? EffectiveFromUtc,
    string? Reason);

public sealed record ApproveMerchantSettingsRequest(
    string? Reason);

public sealed record PlatformCurrencyOptionDto(
    string Code,
    string Name,
    string Symbol,
    int Decimals,
    bool IsDefault);

public sealed record PlatformPaymentMethodOptionDto(
    string Code,
    string Name,
    string ProviderType,
    bool IsActive);

public sealed record PlatformFeePlanOptionDto(
    string Code,
    string Name,
    string Description,
    string FeeType,
    int DefaultPercentageBps,
    decimal FixedAmountEtb);

public sealed record PlatformPolicyLimitsDto(
    decimal MaxPerTransactionEtb,
    decimal MaxDailyLimitEtb,
    decimal MinTransactionEtb,
    bool RequireDualApprovalForLimitIncreases);

public sealed record PlatformConfigurationOptionsDto(
    IReadOnlyList<PlatformCurrencyOptionDto> Currencies,
    IReadOnlyList<PlatformPaymentMethodOptionDto> PaymentMethods,
    IReadOnlyList<PlatformFeePlanOptionDto> FeePlans,
    PlatformPolicyLimitsDto PolicyLimits);

public sealed record MerchantDocumentRequirementDto(
    Guid Id,
    string Name,
    string Description,
    DocumentCategory DocumentCategory,
    IReadOnlyList<string> AllowedExtensions,
    IReadOnlyList<string> AllowedMimeTypes,
    long MaxFileSizeBytes,
    bool IsRequired,
    bool IsActive);

public sealed record MerchantIntegrationConfigurationDto(
    Guid MerchantId,
    decimal MaxPerTransaction,
    decimal DailyLimit,
    IReadOnlyList<string> AllowedCurrencies,
    IReadOnlyList<string> EnabledPaymentMethods,
    string FeePlanCode,
    DateTime EffectiveFromUtc,
    IReadOnlyList<MerchantDocumentRequirementDto> DocumentRequirements);

public interface IMerchantConfigurationService
{
    Task<MerchantSettingsDto?> GetCurrentSettingsAsync(Guid merchantId, CancellationToken ct = default);
    Task<IReadOnlyList<MerchantSettingsDto>> GetSettingsVersionsAsync(Guid merchantId, CancellationToken ct = default);
    Task<MerchantSettingsDto> SubmitSettingsAsync(Guid merchantId, Guid actorId, SubmitMerchantSettingsRequest request, CancellationToken ct = default);
    Task<MerchantSettingsDto> ApproveSettingsAsync(Guid merchantId, Guid versionId, Guid actorId, string? reason, CancellationToken ct = default);
    Task<PlatformConfigurationOptionsDto> GetOptionsAsync(CancellationToken ct = default);
    Task<IReadOnlyList<MerchantDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(Guid merchantId, CancellationToken ct = default);
    Task<MerchantIntegrationConfigurationDto> GetMerchantIntegrationConfigurationAsync(Guid merchantId, CancellationToken ct = default);
}
