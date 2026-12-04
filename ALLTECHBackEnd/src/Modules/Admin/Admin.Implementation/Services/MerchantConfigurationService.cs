using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class MerchantConfigurationService(AdminDbContext db, IMemoryCache cache) : IMerchantConfigurationService
{
    private const string CacheKeyPrefix = "merchant_settings_";
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);

    // Platform Policy Limits
    public const decimal PlatformMaxPerTxnEtb = 5_000_000.00m; // 5M ETB
    public const decimal PlatformMaxDailyLimitEtb = 50_000_000.00m; // 50M ETB
    public const decimal PlatformMinTxnEtb = 1.00m;

    private static readonly HashSet<string> PlatformCurrencies = new(StringComparer.OrdinalIgnoreCase)
    {
        "ETB", "USD", "EUR", "GBP"
    };

    private static readonly HashSet<string> PlatformPaymentMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "telebirr", "cbebirr", "mpesa", "card"
    };

    private static readonly Dictionary<string, (string Name, string Desc, string FeeType, int Bps, decimal Fixed)> PlatformFeePlans =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["standard_merchant"] = ("Standard Merchant", "1.5% blended rate with 1 ETB min / 50 ETB cap", "blended", 150, 0m),
            ["high_volume_merchant"] = ("High Volume Merchant", "1.2% blended rate for high-velocity merchants", "blended", 120, 0m),
            ["flat_rate"] = ("Flat Rate Plan", "Fixed 5.00 ETB per transaction fee", "fixed", 0, 5.00m),
            ["enterprise_tiered"] = ("Enterprise Tiered Plan", "Volume-tiered fee plan from 1.0% to 1.4%", "tiered", 100, 0m)
        };

    public async Task<MerchantSettingsDto?> GetCurrentSettingsAsync(Guid merchantId, CancellationToken ct = default)
    {
        var cacheKey = $"{CacheKeyPrefix}{merchantId}_active";
        if (cache.TryGetValue<MerchantSettingsDto>(cacheKey, out var cached) && cached is not null)
        {
            return cached;
        }

        var now = DateTime.UtcNow;
        var setting = await db.MerchantSettings.AsNoTracking()
            .Where(s => s.MerchantId == merchantId && s.Status == "active" && s.EffectiveFromUtc <= now)
            .OrderByDescending(s => s.Version)
            .FirstOrDefaultAsync(ct);

        if (setting is null)
        {
            return null;
        }

        var dto = ToDto(setting);
        cache.Set(cacheKey, dto, CacheTtl);
        return dto;
    }

    public async Task<IReadOnlyList<MerchantSettingsDto>> GetSettingsVersionsAsync(Guid merchantId, CancellationToken ct = default)
    {
        var versions = await db.MerchantSettings.AsNoTracking()
            .Where(s => s.MerchantId == merchantId)
            .OrderByDescending(s => s.Version)
            .ToListAsync(ct);

        return versions.Select(ToDto).ToList();
    }

    public async Task<MerchantSettingsDto> SubmitSettingsAsync(
        Guid merchantId,
        Guid actorId,
        SubmitMerchantSettingsRequest request,
        CancellationToken ct = default)
    {
        ValidateRequest(request);

        var currentActive = await db.MerchantSettings
            .Where(s => s.MerchantId == merchantId && s.Status == "active")
            .OrderByDescending(s => s.Version)
            .FirstOrDefaultAsync(ct);

        var nextVersion = await db.MerchantSettings
            .Where(s => s.MerchantId == merchantId)
            .MaxAsync(s => (int?)s.Version, ct) ?? 0;
        nextVersion++;

        var planCode = request.FeePlanCode.Trim().ToLowerInvariant();
        PlatformFeePlans.TryGetValue(planCode, out var planInfo);
        var planName = planInfo.Name ?? planCode;

        var isLimitIncrease = currentActive != null &&
            (request.MaxPerTransaction > currentActive.MaxPerTransaction || request.DailyLimit > currentActive.DailyLimit);

        var effectiveFrom = request.EffectiveFromUtc ?? DateTime.UtcNow;
        var now = DateTime.UtcNow;

        if (isLimitIncrease)
        {
            // Dual Approval required: creates ApprovalRequest in pending status
            var approval = new ApprovalRequest
            {
                ActionType = "merchant.settings.increase_limit",
                TargetModule = "admin",
                TargetEntityType = "MerchantSettings",
                TargetEntityId = merchantId,
                ProposalJson = JsonSerializer.Serialize(new
                {
                    merchantId,
                    version = nextVersion,
                    maxPerTransaction = request.MaxPerTransaction,
                    dailyLimit = request.DailyLimit,
                    allowedCurrencies = request.AllowedCurrencies,
                    enabledPaymentMethods = request.EnabledPaymentMethods,
                    feePlanCode = planCode,
                    feePlanName = planName,
                    effectiveFromUtc = effectiveFrom,
                    reason = request.Reason
                }),
                CurrentJson = currentActive != null
                    ? JsonSerializer.Serialize(new
                    {
                        currentActive.Version,
                        currentActive.MaxPerTransaction,
                        currentActive.DailyLimit,
                        currentActive.AllowedCurrencies,
                        currentActive.EnabledPaymentMethods,
                        currentActive.FeePlanCode
                    })
                    : "{}",
                RiskLevel = "medium",
                AmountMinor = (long)(request.DailyLimit * 100),
                Currency = "ETB",
                RequestedBy = actorId,
                RequestedAtUtc = now,
                Reason = request.Reason ?? "Transaction limit increase requested.",
                Status = "pending",
                ExpiresAtUtc = now.AddHours(24),
                RequiredApprovals = 1,
                ExecutionState = "not_started",
                RowVersion = 0
            };

            db.ApprovalRequests.Add(approval);

            var pendingSetting = new MerchantSettings
            {
                MerchantId = merchantId,
                MaxPerTransaction = request.MaxPerTransaction,
                DailyLimit = request.DailyLimit,
                AllowedCurrencies = request.AllowedCurrencies.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                EnabledPaymentMethods = request.EnabledPaymentMethods.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                FeePlanCode = planCode,
                FeePlanName = planName,
                Version = nextVersion,
                Status = "pending_approval",
                EffectiveFromUtc = effectiveFrom,
                CreatedBy = actorId,
                ApprovalRequestId = approval.Id,
                ChangeReason = request.Reason,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            db.MerchantSettings.Add(pendingSetting);
            await db.SaveChangesAsync(ct);
            InvalidateCache(merchantId);

            return ToDto(pendingSetting);
        }

        // Limit decrease or initial configuration: applies directly
        if (currentActive != null && effectiveFrom <= now)
        {
            currentActive.Status = "retired";
            currentActive.EffectiveToUtc = now;
            currentActive.UpdatedAtUtc = now;
        }

        var activeSetting = new MerchantSettings
        {
            MerchantId = merchantId,
            MaxPerTransaction = request.MaxPerTransaction,
            DailyLimit = request.DailyLimit,
            AllowedCurrencies = request.AllowedCurrencies.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            EnabledPaymentMethods = request.EnabledPaymentMethods.Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            FeePlanCode = planCode,
            FeePlanName = planName,
            Version = nextVersion,
            Status = "active",
            EffectiveFromUtc = effectiveFrom,
            CreatedBy = actorId,
            ApprovedBy = actorId,
            ApprovedAtUtc = now,
            ChangeReason = request.Reason,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.MerchantSettings.Add(activeSetting);
        await db.SaveChangesAsync(ct);
        InvalidateCache(merchantId);

        return ToDto(activeSetting);
    }

    public async Task<MerchantSettingsDto> ApproveSettingsAsync(
        Guid merchantId,
        Guid versionId,
        Guid actorId,
        string? reason,
        CancellationToken ct = default)
    {
        var version = await db.MerchantSettings
            .FirstOrDefaultAsync(s => s.Id == versionId && s.MerchantId == merchantId, ct)
            ?? throw new DomainException(404, "merchant_settings.not_found", "Settings version was not found.");

        if (version.Status != "pending_approval")
        {
            throw new DomainException(409, "merchant_settings.invalid_state", $"Cannot approve settings in '{version.Status}' state.");
        }

        // Separation of duties check
        if (version.CreatedBy.HasValue && version.CreatedBy.Value == actorId)
        {
            throw new DomainException(403, "approval.self_approval_forbidden", "Separation of duties required: you cannot approve your own configuration change.");
        }

        var now = DateTime.UtcNow;

        // Retire previous active version
        var currentActive = await db.MerchantSettings
            .Where(s => s.MerchantId == merchantId && s.Status == "active")
            .ToListAsync(ct);

        foreach (var act in currentActive)
        {
            act.Status = "retired";
            act.EffectiveToUtc = now;
            act.UpdatedAtUtc = now;
        }

        version.Status = "active";
        version.ApprovedBy = actorId;
        version.ApprovedAtUtc = now;
        version.UpdatedAtUtc = now;

        // If linked to an ApprovalRequest, mark the approval decided as well
        if (version.ApprovalRequestId.HasValue)
        {
            var approval = await db.ApprovalRequests
                .FirstOrDefaultAsync(a => a.Id == version.ApprovalRequestId.Value, ct);

            if (approval != null && approval.Status == "pending")
            {
                var decision = new ApprovalDecision
                {
                    ApprovalId = approval.Id,
                    DecidedBy = actorId,
                    Decision = "approved",
                    Reason = reason ?? "Merchant settings limit increase approved by administrator.",
                    DecidedAtUtc = now
                };
                db.ApprovalDecisions.Add(decision);
                approval.Status = "approved";
                approval.ExecutionState = "applied";
            }
        }

        await db.SaveChangesAsync(ct);
        InvalidateCache(merchantId);

        return ToDto(version);
    }

    public Task<PlatformConfigurationOptionsDto> GetOptionsAsync(CancellationToken ct = default)
    {
        var currencies = new List<PlatformCurrencyOptionDto>
        {
            new("ETB", "Ethiopian Birr", "Br", 2, true),
            new("USD", "US Dollar", "$", 2, false),
            new("EUR", "Euro", "€", 2, false),
            new("GBP", "British Pound", "£", 2, false)
        };

        var methods = new List<PlatformPaymentMethodOptionDto>
        {
            new("telebirr", "Telebirr Mobile Money", "wallet", true),
            new("cbebirr", "CBE Birr", "wallet", true),
            new("mpesa", "M-PESA", "wallet", true),
            new("card", "Debit / Credit Cards", "card", true)
        };

        var feePlans = PlatformFeePlans.Select(kv => new PlatformFeePlanOptionDto(
            kv.Key,
            kv.Value.Name,
            kv.Value.Desc,
            kv.Value.FeeType,
            kv.Value.Bps,
            kv.Value.Fixed)).ToList();

        var policyLimits = new PlatformPolicyLimitsDto(
            PlatformMaxPerTxnEtb,
            PlatformMaxDailyLimitEtb,
            PlatformMinTxnEtb,
            RequireDualApprovalForLimitIncreases: true);

        return Task.FromResult(new PlatformConfigurationOptionsDto(currencies, methods, feePlans, policyLimits));
    }

    public async Task<IReadOnlyList<MerchantDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(
        Guid merchantId,
        CancellationToken ct = default)
    {
        var docTypes = await db.DocumentTypes.AsNoTracking()
            .Where(d => d.IsActive && d.Module == "merchant")
            .OrderBy(d => d.Name)
            .ToListAsync(ct);

        return docTypes.Select(d => new MerchantDocumentRequirementDto(
            d.Id,
            d.Name,
            d.Description ?? string.Empty,
            d.DocumentCategory,
            d.AllowedExtensions,
            d.AllowedMimeTypes,
            d.MaxFileSizeBytes,
            d.IsRequired,
            d.IsActive)).ToList();
    }

    public async Task<MerchantIntegrationConfigurationDto> GetMerchantIntegrationConfigurationAsync(
        Guid merchantId,
        CancellationToken ct = default)
    {
        var active = await GetCurrentSettingsAsync(merchantId, ct);
        if (active == null)
        {
            throw new DomainException(404, "merchant_settings.not_configured", "Approved merchant configuration has not been set for this account.");
        }

        var docReqs = await GetMerchantDocumentRequirementsAsync(merchantId, ct);

        return new MerchantIntegrationConfigurationDto(
            active.MerchantId,
            active.MaxPerTransaction,
            active.DailyLimit,
            active.AllowedCurrencies,
            active.EnabledPaymentMethods,
            active.FeePlanCode,
            active.EffectiveFromUtc,
            docReqs);
    }

    private void InvalidateCache(Guid merchantId)
    {
        cache.Remove($"{CacheKeyPrefix}{merchantId}_active");
    }

    private static void ValidateRequest(SubmitMerchantSettingsRequest request)
    {
        if (request.MaxPerTransaction <= 0)
        {
            throw new DomainException(400, "merchant_settings.invalid_max_per_txn", "Per-transaction maximum must be greater than zero.");
        }

        if (request.MaxPerTransaction > PlatformMaxPerTxnEtb)
        {
            throw new DomainException(400, "merchant_settings.exceeds_platform_max",
                $"Per-transaction maximum cannot exceed the platform policy ceiling of {PlatformMaxPerTxnEtb:N2} ETB.");
        }

        if (request.DailyLimit < request.MaxPerTransaction)
        {
            throw new DomainException(400, "merchant_settings.invalid_daily_limit", "Daily limit cannot be less than per-transaction maximum.");
        }

        if (request.DailyLimit > PlatformMaxDailyLimitEtb)
        {
            throw new DomainException(400, "merchant_settings.daily_limit_exceeds_platform_max",
                $"Daily limit cannot exceed the platform policy ceiling of {PlatformMaxDailyLimitEtb:N2} ETB.");
        }

        if (request.AllowedCurrencies == null || request.AllowedCurrencies.Count == 0)
        {
            throw new DomainException(400, "merchant_settings.missing_currencies", "At least one allowed currency must be configured.");
        }

        foreach (var c in request.AllowedCurrencies)
        {
            if (!PlatformCurrencies.Contains(c.Trim()))
            {
                throw new DomainException(400, "merchant_settings.unsupported_currency", $"Currency '{c}' is not supported by the platform.");
            }
        }

        if (request.EnabledPaymentMethods == null || request.EnabledPaymentMethods.Count == 0)
        {
            throw new DomainException(400, "merchant_settings.missing_payment_methods", "At least one enabled payment method must be configured.");
        }

        foreach (var m in request.EnabledPaymentMethods)
        {
            if (!PlatformPaymentMethods.Contains(m.Trim()))
            {
                throw new DomainException(400, "merchant_settings.unsupported_payment_method", $"Payment method '{m}' is not supported or active on the platform.");
            }
        }

        var planCode = request.FeePlanCode.Trim().ToLowerInvariant();
        if (!PlatformFeePlans.ContainsKey(planCode))
        {
            throw new DomainException(400, "merchant_settings.invalid_fee_plan", $"Fee plan '{request.FeePlanCode}' is not a valid platform fee plan.");
        }
    }

    private static MerchantSettingsDto ToDto(MerchantSettings s) => new(
        s.Id,
        s.MerchantId,
        s.MaxPerTransaction,
        s.DailyLimit,
        s.AllowedCurrencies,
        s.EnabledPaymentMethods,
        s.FeePlanCode,
        s.FeePlanName,
        s.Version,
        s.Status,
        s.EffectiveFromUtc,
        s.EffectiveToUtc,
        s.CreatedBy,
        s.ApprovedBy,
        s.ApprovedAtUtc,
        s.ApprovalRequestId,
        s.ChangeReason,
        s.CreatedAtUtc,
        s.UpdatedAtUtc ?? s.CreatedAtUtc);
}
