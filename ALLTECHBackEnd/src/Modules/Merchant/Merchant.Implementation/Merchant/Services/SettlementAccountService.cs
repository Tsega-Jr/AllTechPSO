using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.Services;

public partial class SettlementAccountService(MerchantDbContext dbContext) : ISettlementAccountService
{
    /// <summary>Disbursements are held for 24h after the bank details change, per the portal's security notice.</summary>
    private static readonly TimeSpan VerificationHold = TimeSpan.FromHours(24);

    public async Task<SettlementAccountDto?> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var merchantId = await ResolveMerchantIdAsync(userId, cancellationToken);

        var account = await dbContext.SettlementAccounts
            .FirstOrDefaultAsync(a => a.MerchantId == merchantId, cancellationToken);

        if (account is null)
        {
            return null;
        }

        // Automated Expiry Transition: If 24-hour verification hold has passed, mark as Verified
        if (account.Status == SettlementAccountStatus.PendingVerification
            && account.VerificationHoldExpiresAtUtc.HasValue
            && account.VerificationHoldExpiresAtUtc.Value <= DateTime.UtcNow)
        {
            account.Status = SettlementAccountStatus.Verified;
            account.VerifiedAtUtc ??= account.VerificationHoldExpiresAtUtc.Value;
            account.UpdatedAtUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return MapToDto(account);
    }

    public async Task<SettlementAccountDto> UpdateAsync(
        Guid userId,
        UpsertSettlementAccountRequest request,
        CancellationToken cancellationToken = default)
    {
        var providerCode = request.EffectiveProviderCode;
        var accountNumber = Regex.Replace(request.AccountNumber ?? string.Empty, @"\s+", " ").Trim();
        var accountHolderName = request.AccountHolderName?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(providerCode) || providerCode.Length < 2)
        {
            throw new DomainException(400, "settlement_account.provider_required", "A payment provider must be selected.");
        }
        if (accountNumber.Length < 4 || accountNumber.Length > 34)
        {
            throw new DomainException(400, "settlement_account.account_number_invalid", "Bank account number must be between 4 and 34 characters.");
        }
        if (!AccountNumberRegex().IsMatch(accountNumber))
        {
            throw new DomainException(400, "settlement_account.account_number_invalid", "Bank account number may only contain digits and spaces.");
        }
        if (accountHolderName.Length < 2)
        {
            throw new DomainException(400, "settlement_account.account_holder_required", "Account holder name must match the commercial bank records.");
        }
        if (accountHolderName.Any(char.IsDigit))
        {
            throw new DomainException(400, "settlement_account.account_holder_invalid", "Account holder name cannot contain numbers.");
        }

        var merchantId = await ResolveMerchantIdAsync(userId, cancellationToken);
        var now = DateTime.UtcNow;

        var account = await dbContext.SettlementAccounts
            .FirstOrDefaultAsync(a => a.MerchantId == merchantId, cancellationToken);

        if (account is null)
        {
            // Only the create path needs the merchant's settlement currency —
            // project the single column instead of materializing the entity.
            var settlementCurrency = await dbContext.Merchants
                .AsNoTracking()
                .Where(m => m.Id == merchantId)
                .Select(m => m.SettlementCurrency)
                .FirstOrDefaultAsync(cancellationToken);

            if (settlementCurrency is null)
            {
                throw new DomainException(404, "merchant.not_found", "No merchant profile exists. Please complete registration first.");
            }

            account = new SettlementAccount
            {
                MerchantId = merchantId,
                ProviderCode = providerCode,
                AccountNumber = accountNumber,
                AccountHolderName = accountHolderName,
                Currency = settlementCurrency,
                Status = SettlementAccountStatus.PendingVerification,
                VerificationHoldExpiresAtUtc = now.Add(VerificationHold),
                ChangedByUserId = userId == Guid.Empty ? null : userId
            };
            dbContext.SettlementAccounts.Add(account);

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchantId,
                ActorUserId = userId == Guid.Empty ? null : userId,
                ActorEmail = string.Empty,
                ActionType = "SettlementAccountCreated",
                FieldName = "SettlementAccount",
                OldValue = null,
                NewValue = $"{providerCode} ({MaskAccount(accountNumber)})",
                Reason = "Initial settlement account configured; 24-hour verification hold active."
            });
        }
        else
        {
            var detailsChanged =
                !string.Equals(account.ProviderCode, providerCode, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(NormalizeAccountNumber(account.AccountNumber), NormalizeAccountNumber(accountNumber), StringComparison.Ordinal) ||
                !string.Equals(account.AccountHolderName, accountHolderName, StringComparison.Ordinal);

            if (detailsChanged)
            {
                var oldDesc = $"{account.ProviderCode} ({MaskAccount(account.AccountNumber)})";
                var newDesc = $"{providerCode} ({MaskAccount(accountNumber)})";

                account.ProviderCode = providerCode;
                account.AccountNumber = accountNumber;
                account.AccountHolderName = accountHolderName;
                account.Status = SettlementAccountStatus.PendingVerification;
                account.VerifiedAtUtc = null;
                account.VerificationHoldExpiresAtUtc = now.Add(VerificationHold);
                account.ChangedByUserId = userId == Guid.Empty ? null : userId;
                account.UpdatedAtUtc = now;

                dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
                {
                    MerchantId = merchantId,
                    ActorUserId = userId == Guid.Empty ? null : userId,
                    ActorEmail = string.Empty,
                    ActionType = "SettlementAccountUpdated",
                    FieldName = "SettlementAccount",
                    OldValue = oldDesc,
                    NewValue = newDesc,
                    Reason = "Bank details updated; 24-hour verification hold applied for security compliance."
                });
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return MapToDto(account);
    }

    /// <summary>
    /// Resolves the merchant id for the caller using two indexed, projection-only
    /// queries (no tracked entities): first the caller's latest merchant-user
    /// mapping, then — development fallback only — the latest merchant id.
    /// </summary>
    private async Task<Guid> ResolveMerchantIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (userId != Guid.Empty)
        {
            var mappedMerchantId = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .Select(mu => mu.MerchantId!.Value)
                .FirstOrDefaultAsync(cancellationToken);

            if (mappedMerchantId != Guid.Empty)
            {
                return mappedMerchantId;
            }
        }

        throw new DomainException(404, "merchant.not_found", "No active merchant association found for this user.");
    }

    private static string NormalizeAccountNumber(string? accountNumber)
        => Regex.Replace(accountNumber ?? string.Empty, @"\s+", string.Empty).ToUpperInvariant();

    private static SettlementAccountDto MapToDto(SettlementAccount entity)
    {
        var status = entity.Status;
        var verifiedAtUtc = entity.VerifiedAtUtc;
        if (status == SettlementAccountStatus.PendingVerification
            && entity.VerificationHoldExpiresAtUtc.HasValue
            && entity.VerificationHoldExpiresAtUtc.Value <= DateTime.UtcNow)
        {
            status = SettlementAccountStatus.Verified;
            verifiedAtUtc ??= entity.VerificationHoldExpiresAtUtc.Value;
        }

        return new(
            entity.Id,
            entity.MerchantId,
            entity.ProviderCode,
            entity.AccountNumber,
            entity.AccountHolderName,
            entity.Currency,
            status,
            entity.VerificationHoldExpiresAtUtc,
            verifiedAtUtc,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc,
            BankName: entity.ProviderCode,
            ProviderName: entity.ProviderCode);
    }

    [GeneratedRegex(@"^[0-9 ]+$")]
    private static partial Regex AccountNumberRegex();

    private static string MaskAccount(string number)
    {
        var clean = number.Replace(" ", "");
        return clean.Length > 4 ? $"•••• {clean[^4..]}" : clean;
    }
}

