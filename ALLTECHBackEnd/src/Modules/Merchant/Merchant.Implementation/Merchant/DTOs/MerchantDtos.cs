using System.ComponentModel.DataAnnotations;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Implementation.DTOs;

public sealed record MerchantDto(
    Guid Id,
    string LegalName,
    string? TradeName,
    string? Tin,
    MerchantStatus Status,
    string? SupportPhone = null,
    string? SupportEmail = null,
    Guid? OrganizationId = null,
    string? OrganizationName = null,
    bool JoinedExistingOrganization = false,
    LegalEntityType? LegalEntityType = null,
    string? RegistrationNumber = null,
    string? BusinessSector = null,
    string? PhysicalAddress = null,
    string? Website = null)
{
    public MerchantDto(
        Guid id,
        string legalName,
        string? tradeName,
        string? tin,
        MerchantStatus status,
        string? supportPhone,
        string? supportEmail)
        : this(id, legalName, tradeName, tin, status, supportPhone, supportEmail, null, null, false, null, null, null, null, null)
    {
    }
}

public record ApplyMerchantRequest(
    [param: Required, StringLength(200)] string FullName,
    [param: Required, StringLength(200)] string BusinessName,
    [param: EmailAddress, StringLength(320)] string? Email,
    [param: Required, StringLength(64)] string Phone,
    [param: StringLength(50)] string? Tin,
    [param: Required, DataType(DataType.Password), StringLength(512)] string Password,
    bool RegisterOrganization = false,
    [param: StringLength(200)] string? OrganizationName = null,
    [param: StringLength(200)] string? OrganizationLegalName = null,
    [param: StringLength(100)] string? OrganizationCountry = null,
    [param: StringLength(200)] string? LegalName = null,
    [param: StringLength(200)] string? TradeName = null,
    LegalEntityType LegalEntityType = LegalEntityType.PrivateLimitedCompany,
    [param: StringLength(100)] string? RegistrationNumber = null,
    [param: StringLength(100)] string? BusinessSector = null,
    [param: StringLength(500)] string? PhysicalAddress = null,
    bool IsDraft = true,
    [param: StringLength(4096)] string? CaptchaToken = null)
{
    public override string ToString()
    {
        var maskedPhone = AllTech.Merchants.Implementation.Services.DataMaskingHelper.MaskPhone(Phone);
        var maskedEmail = AllTech.Merchants.Implementation.Services.DataMaskingHelper.MaskEmail(Email);
        return $"ApplyMerchantRequest {{ FullName = {FullName}, BusinessName = {BusinessName}, Email = {maskedEmail}, Phone = {maskedPhone}, Password = [REDACTED], RegisterOrganization = {RegisterOrganization}, IsDraft = {IsDraft} }}";
    }
}

public record UpdateMerchantApplicationRequest(
    [param: Required, StringLength(200)] string LegalName,
    [param: StringLength(200)] string? TradeName = null,
    LegalEntityType LegalEntityType = LegalEntityType.PrivateLimitedCompany,
    [param: StringLength(50)] string? Tin = null,
    [param: StringLength(100)] string? RegistrationNumber = null,
    [param: StringLength(100)] string? BusinessSector = null,
    [param: StringLength(500)] string? PhysicalAddress = null,
    [param: StringLength(32)] string? SupportPhone = null,
    [param: EmailAddress, StringLength(320)] string? SupportEmail = null,
    [param: StringLength(500)] string? Website = null,
    bool SubmitForReview = false);

public record CreateOrganizationMerchantRequest(
    [param: Required, StringLength(200)] string LegalName,
    [param: StringLength(200)] string? TradeName = null,
    LegalEntityType LegalEntityType = LegalEntityType.PrivateLimitedCompany,
    [param: StringLength(50)] string? Tin = null,
    [param: StringLength(100)] string? RegistrationNumber = null,
    [param: StringLength(100)] string? BusinessSector = null,
    [param: StringLength(500)] string? PhysicalAddress = null,
    [param: EmailAddress, StringLength(320)] string? SupportEmail = null,
    [param: StringLength(32)] string? SupportPhone = null,
    [param: StringLength(500)] string? Website = null);

public sealed record MerchantDetailDto(
    Guid Id,
    string LegalEntityType,
    string LegalName,
    string? TradeName,
    string? Tin,
    string? RegistrationNumber,
    string? BusinessSector,
    string? SupportEmail,
    string? SupportPhone,
    string? PhysicalAddress,
    string? Website,
    string? Status = null);

public record UpdateMerchantContactRequest(
    [param: StringLength(200)] string? TradeName = null,
    [param: StringLength(32)] string? SupportPhone = null,
    [param: EmailAddress, StringLength(320)] string? SupportEmail = null,
    [param: StringLength(500)] string? PhysicalAddress = null,
    [param: StringLength(500)] string? Website = null);

public sealed record MerchantAuditLogDto(
    Guid Id,
    Guid MerchantId,
    Guid? ActorUserId,
    string ActorEmail,
    string ActionType,
    string FieldName,
    string? OldValue,
    string? NewValue,
    string? IpAddress,
    string? Reason,
    DateTime CreatedAtUtc);

public sealed record EventNotificationPreferenceDto(
    string EventKey,
    string EventName,
    string Description,
    bool EmailEnabled,
    bool SmsEnabled);

public sealed record MerchantPreferencesDto(
    string Language = "en",
    string Timezone = "Africa/Addis_Ababa",
    string DateFormat = "DD/MM/YYYY",
    string PreferredCurrency = "ETB",
    string CheckoutTimeout = "30",
    bool AutoRetryFailed = true,
    bool AllowPartialRefunds = false,
    string? NotificationEmail = null,
    string? NotificationPhone = null,
    bool CustomerReceiptEmail = true,
    bool CustomerReceiptSms = false,
    List<EventNotificationPreferenceDto>? EventChannels = null,
    string? CallbackUrl = null,
    string? ReturnUrl = null);

public sealed record TestPingRequest(
    [Required, Url] string Url,
    string? HttpMethod = "POST");

public sealed record PingTestResultDto(
    bool Success,
    int? StatusCode,
    string Message,
    long ElapsedMilliseconds);

public sealed record TransactionInquiryResponseDto(
    string TransactionId,
    string Status,
    bool IsPaid,
    string? ProviderReference,
    string Message,
    DateTime CheckedAtUtc,
    bool RateLimited = false,
    int? RetryAfterSeconds = null);


