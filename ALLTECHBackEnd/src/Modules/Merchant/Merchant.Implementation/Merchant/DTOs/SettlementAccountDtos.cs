using System.ComponentModel.DataAnnotations;

namespace AllTech.Merchants.Implementation.DTOs;

/// <summary>Read model for the merchant's designated settlement (payout) bank account.</summary>
public sealed record SettlementAccountDto(
    Guid Id,
    Guid MerchantId,
    string ProviderCode,
    string AccountNumber,
    string AccountHolderName,
    string Currency,
    SettlementAccountStatus Status,
    DateTime? VerificationHoldExpiresAtUtc,
    DateTime? VerifiedAtUtc,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc,
    string? BankName = null,
    string? ProviderName = null);

/// <summary>Create/update payload for the authenticated merchant's settlement bank account.</summary>
public record UpsertSettlementAccountRequest(
    string? ProviderCode,
    [param: Required, StringLength(34, MinimumLength = 4)] string AccountNumber,
    [param: Required, StringLength(200, MinimumLength = 2)] string AccountHolderName,
    string? BankName = null)
{
    public string EffectiveProviderCode => !string.IsNullOrWhiteSpace(ProviderCode) ? ProviderCode.Trim() : (BankName?.Trim() ?? string.Empty);
}
