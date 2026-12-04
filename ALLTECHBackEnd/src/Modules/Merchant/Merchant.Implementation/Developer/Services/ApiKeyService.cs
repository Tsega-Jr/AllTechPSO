using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using DeveloperEntity = AllTech.Merchants.Infrastructure.Models.Developers.Developer;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class ApiKeyService(
    MerchantDbContext dbContext,
    IEnvironmentContext envContext,
    IConfiguration configuration,
    IHttpClientFactory httpClientFactory,
    ILogger<ApiKeyService> logger,
    IAdminApiClient? adminApiClient = null) : IApiKeyService
{

    public async Task<MerchantApiKeyDto> GetActiveKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        var isSandbox = string.Equals(environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Sandbox", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);

        var appEnv = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
        var envDisplay = isSandbox ? "Test" : "Live";

        var key = await dbContext.ApiKeys
            .Where(k => k.ApplicationId == app.Id && k.Environment == appEnv && k.Status == ApiKeyStatus.Active)
            .OrderByDescending(k => k.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        if (key is null)
        {
            // Auto-provision initial key pair for this environment
            var newSecret = ApiKeySecurity.GenerateSecretKey(isSandbox);
            var newPublic = ApiKeySecurity.GeneratePublicKey(isSandbox);
            var encrypted = StoredHint(newSecret);
            var hash = ApiKeySecurity.HashKey(newSecret);

            key = new ApiKey
            {
                ApplicationId = app.Id,
                KeyLabel = $"{newPublic}|{encrypted}|{envDisplay} API Key",
                KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix,
                KeyHash = hash,
                Environment = appEnv,
                Status = ApiKeyStatus.Active,
                ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
            };

            dbContext.ApiKeys.Add(key);

            dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
            {
                MerchantId = merchant.Id,
                ActorUserId = userId,
                ActionType = "API_KEY_CREATED",
                FieldName = "ApiKey",
                OldValue = null,
                NewValue = $"{key.KeyPrefix}•••• [Name: {envDisplay} API Key, Env: {envDisplay}]",
                Reason = "Initial API key provisioned"
            });

            await dbContext.SaveChangesAsync(ct);

            return new MerchantApiKeyDto(
                key.Id,
                key.ApplicationId,
                envDisplay,
                newPublic,
                FormatMaskedSecret(key.KeyPrefix, newSecret),
                newSecret,
                key.Status,
                key.CreatedAtUtc,
                key.ExpiresAtUtc
            );
        }

        string publicKey;
        // Only a hash of the secret is kept, so an existing key's secret can never be shown again.
        string? secretKey = null;
        string? storedHint = null;

        if (key.KeyLabel.Contains('|'))
        {
            var parts = key.KeyLabel.Split('|');
            publicKey = parts[0];
            storedHint = parts[1];
        }
        else if (key.KeyLabel.StartsWith("pk_"))
        {
            publicKey = key.KeyLabel;
        }
        else
        {
            var prefix = isSandbox ? ApiKeySecurity.PublicTestPrefix : ApiKeySecurity.PublicLivePrefix;
            publicKey = $"{prefix}{key.ApplicationId:N}";
        }

        return new MerchantApiKeyDto(
            key.Id,
            key.ApplicationId,
            envDisplay,
            publicKey,
            FormatMaskedSecret(key.KeyPrefix, storedHint),
            secretKey,
            key.Status,
            key.CreatedAtUtc,
            key.ExpiresAtUtc
        );
    }

    public async Task<MerchantApiKeyDto> RegenerateKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        var isSandbox = string.Equals(environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Sandbox", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);

        var appEnv = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
        var envDisplay = isSandbox ? "Test" : "Live";

        var adminGraceHours = await GetAdminGracePeriodHoursAsync(ct);
        var now = DateTime.UtcNow;

        var existingKeys = await dbContext.ApiKeys
            .Where(k => k.ApplicationId == app.Id && k.Environment == appEnv && k.Status == ApiKeyStatus.Active)
            .ToListAsync(ct);

        var currentKey = existingKeys.OrderByDescending(k => k.CreatedAtUtc).FirstOrDefault();
        var publicKey = currentKey is null
            ? ApiKeySecurity.GeneratePublicKey(isSandbox)
            : currentKey.KeyLabel.Contains('|')
                ? currentKey.KeyLabel.Split('|')[0]
                : currentKey.KeyLabel.StartsWith("pk_", StringComparison.Ordinal)
                    ? currentKey.KeyLabel
                    : $"{(isSandbox ? ApiKeySecurity.PublicTestPrefix : ApiKeySecurity.PublicLivePrefix)}{app.Id:N}";

        foreach (var existing in existingKeys)
        {
            existing.Status = ApiKeyStatus.Rotated;
            existing.ExpiresAtUtc = adminGraceHours > 0 ? now.AddHours(adminGraceHours) : now;
            existing.UpdatedAtUtc = now;
        }

        var newSecret = ApiKeySecurity.GenerateSecretKey(isSandbox);
        var encrypted = StoredHint(newSecret);
        var hash = ApiKeySecurity.HashKey(newSecret);

        var newKey = new ApiKey
        {
            ApplicationId = app.Id,
            KeyLabel = $"{publicKey}|{encrypted}|{envDisplay} API Key",
            KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix,
            KeyHash = hash,
            Environment = appEnv,
            Status = ApiKeyStatus.Active,
            ExpiresAtUtc = now.AddYears(1)
        };

        dbContext.ApiKeys.Add(newKey);

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId,
            ActionType = "API_SECRET_KEY_ROTATED",
            FieldName = "ApiKey",
            OldValue = $"Previous secret keys rotated with {adminGraceHours}h grace period (Expires: {(adminGraceHours > 0 ? now.AddHours(adminGraceHours) : now):u})",
            NewValue = $"{newKey.KeyPrefix}•••• [Name: {envDisplay} API Key, Env: {envDisplay}]",
            Reason = $"API secret key rotated with {adminGraceHours}h grace period configured via Admin module API"
        });

        await dbContext.SaveChangesAsync(ct);

        return new MerchantApiKeyDto(
            newKey.Id,
            newKey.ApplicationId,
            envDisplay,
            publicKey,
            FormatMaskedSecret(newKey.KeyPrefix, newSecret),
            newSecret,
            newKey.Status,
            newKey.CreatedAtUtc,
            newKey.ExpiresAtUtc
        );
    }

    public async Task<MerchantApiKeyDto> RegeneratePublicKeyForMerchantAsync(Guid userId, string? environment = "Live", CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        var isSandbox = string.Equals(environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Sandbox", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);

        var appEnv = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
        var envDisplay = isSandbox ? "Test" : "Live";

        var existingKey = await dbContext.ApiKeys
            .Where(k => k.ApplicationId == app.Id && k.Environment == appEnv && k.Status == ApiKeyStatus.Active)
            .OrderByDescending(k => k.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);

        var newPublic = ApiKeySecurity.GeneratePublicKey(isSandbox);
        string? secretKey;

        if (existingKey == null)
        {
            secretKey = ApiKeySecurity.GenerateSecretKey(isSandbox);
            var encrypted = StoredHint(secretKey);
            var hash = ApiKeySecurity.HashKey(secretKey);

            var newKey = new ApiKey
            {
                ApplicationId = app.Id,
                KeyLabel = $"{newPublic}|{encrypted}|{envDisplay} API Key",
                KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix,
                KeyHash = hash,
                Environment = appEnv,
                Status = ApiKeyStatus.Active,
                ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
            };

            dbContext.ApiKeys.Add(newKey);
            await dbContext.SaveChangesAsync(ct);

            return new MerchantApiKeyDto(
                newKey.Id,
                newKey.ApplicationId,
                envDisplay,
                newPublic,
                FormatMaskedSecret(newKey.KeyPrefix, secretKey),
                secretKey,
                newKey.Status,
                newKey.CreatedAtUtc,
                newKey.ExpiresAtUtc
            );
        }

        string encryptedSecret;
        string keyName = $"{envDisplay} API Key";
        if (existingKey.KeyLabel.Contains('|'))
        {
            var parts = existingKey.KeyLabel.Split('|');
            encryptedSecret = parts[1];
            // The secret is unchanged and not recoverable; only the public key is replaced.
            secretKey = null;
            if (parts.Length > 2 && !string.IsNullOrWhiteSpace(parts[2]))
            {
                keyName = parts[2];
            }
        }
        else
        {
            secretKey = ApiKeySecurity.GenerateSecretKey(isSandbox);
            encryptedSecret = StoredHint(secretKey);
            existingKey.KeyHash = ApiKeySecurity.HashKey(secretKey);
            existingKey.KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix;
        }

        existingKey.KeyLabel = $"{newPublic}|{encryptedSecret}|{keyName}";
        existingKey.UpdatedAtUtc = DateTime.UtcNow;

        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId,
            ActionType = "API_PUBLIC_KEY_REGENERATED",
            FieldName = "ApiKey",
            OldValue = "Previous public key rotated",
            NewValue = newPublic,
            Reason = "Merchant regenerated public API key"
        });

        await dbContext.SaveChangesAsync(ct);

        return new MerchantApiKeyDto(
            existingKey.Id,
            existingKey.ApplicationId,
            envDisplay,
            newPublic,
            FormatMaskedSecret(existingKey.KeyPrefix, secretKey ?? encryptedSecret),
            secretKey,
            existingKey.Status,
            existingKey.CreatedAtUtc,
            existingKey.ExpiresAtUtc
        );
    }

    public async Task<IReadOnlyList<MerchantApiKeyItemDto>> ListMerchantKeysAsync(Guid userId, string? environment = null, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        // Auto-provision initial keys if none exist for this merchant
        var existingCount = await dbContext.ApiKeys.CountAsync(k => k.ApplicationId == app.Id, ct);
        if (existingCount == 0)
        {
            await GetActiveKeyForMerchantAsync(userId, "Test", ct);
            await GetActiveKeyForMerchantAsync(userId, "Live", ct);
        }

        var query = dbContext.ApiKeys
            .AsNoTracking()
            .Where(k => k.ApplicationId == app.Id);

        if (!string.IsNullOrWhiteSpace(environment))
        {
            var isSandbox = string.Equals(environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(environment, "Sandbox", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);

            var appEnv = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
            query = query.Where(k => k.Environment == appEnv);
        }

        var keys = await query
            .OrderByDescending(k => k.CreatedAtUtc)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        return keys.Select(k =>
        {
            var envStr = k.Environment == AppEnvironment.Production ? "Live" : "Test";
            string name;
            string? pubKey = null;
            string? secret = null;

            if (k.KeyLabel.Contains('|'))
            {
                var parts = k.KeyLabel.Split('|');
                pubKey = parts[0];
                if (parts.Length > 1 && !string.IsNullOrWhiteSpace(parts[1]))
                {
                    secret = parts[1]; // non-secret hint (last four characters), used only for masking
                }
                name = parts.Length > 2 ? parts[2] : $"{envStr} API Key";
            }
            else if (!string.IsNullOrWhiteSpace(k.KeyLabel))
            {
                name = k.KeyLabel;
            }
            else
            {
                name = $"{envStr} API Key";
            }

            var isInGrace = k.Status == ApiKeyStatus.Rotated && k.ExpiresAtUtc.HasValue && k.ExpiresAtUtc.Value > now;
            var remainingHours = isInGrace && k.ExpiresAtUtc.HasValue
                ? Math.Max(1, (int)Math.Ceiling((k.ExpiresAtUtc.Value - now).TotalHours))
                : (int?)null;

            var effectiveStatus = k.Status;
            if ((effectiveStatus == ApiKeyStatus.Active || effectiveStatus == ApiKeyStatus.Rotated) && k.ExpiresAtUtc.HasValue && k.ExpiresAtUtc.Value <= now)
            {
                effectiveStatus = ApiKeyStatus.Expired;
            }

            var prefix = !string.IsNullOrEmpty(k.KeyPrefix)
                ? k.KeyPrefix
                : (k.Environment == AppEnvironment.Production ? ApiKeySecurity.SecretLivePrefix : ApiKeySecurity.SecretTestPrefix);

            return new MerchantApiKeyItemDto(
                k.Id,
                name,
                envStr,
                prefix,
                FormatMaskedSecret(prefix, secret),
                pubKey,
                effectiveStatus,
                k.CreatedAtUtc,
                k.ExpiresAtUtc,
                k.RevokedAtUtc,
                k.LastUsedAtUtc,
                isInGrace,
                remainingHours
            );
        }).ToList();
    }

    public async Task<MerchantApiKeyDto> RotateMerchantKeyAsync(Guid userId, Guid keyId, RotateMerchantApiKeyRequest? request = null, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        var existing = await dbContext.ApiKeys.FirstOrDefaultAsync(k => k.Id == keyId && k.ApplicationId == app.Id, ct);
        if (existing is null)
        {
            throw new DomainException(404, "api_key.not_found", "API key not found.");
        }

        if (existing.Status == ApiKeyStatus.Revoked)
        {
            throw new DomainException(400, "api_key.already_revoked", "Cannot rotate a revoked API key.");
        }

        var isSandbox = existing.Environment != AppEnvironment.Production;
        var envDisplay = isSandbox ? "Test" : "Live";
        var prefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix;

        // Retrieve grace period configured in the Admin module (or fallback until Admin API is configured)
        var adminGraceHours = await GetAdminGracePeriodHoursAsync(ct);
        var reqGrace = request?.GracePeriodHours;
        var graceHours = reqGrace.HasValue && reqGrace.Value >= 0 ? reqGrace.Value : adminGraceHours;
        graceHours = Math.Clamp(graceHours, 0, 720);
        var now = DateTime.UtcNow;

        existing.Status = ApiKeyStatus.Rotated;
        existing.ExpiresAtUtc = graceHours > 0 ? now.AddHours(graceHours) : now;
        existing.UpdatedAtUtc = now;

        var keyName = !string.IsNullOrWhiteSpace(request?.NewName)
            ? request.NewName.Trim()
            : (!string.IsNullOrWhiteSpace(existing.KeyLabel) && !existing.KeyLabel.Contains('|')
                ? existing.KeyLabel
                : (existing.KeyLabel.Contains('|') && existing.KeyLabel.Split('|').Length > 2 ? existing.KeyLabel.Split('|')[2] : $"{envDisplay} API Key (Rotated)"));

        var newSecret = ApiKeySecurity.GenerateSecretKey(isSandbox);
        var newPublic = ApiKeySecurity.GeneratePublicKey(isSandbox);
        var encrypted = StoredHint(newSecret);
        var newHash = ApiKeySecurity.HashKey(newSecret);

        var newKey = new ApiKey
        {
            ApplicationId = app.Id,
            KeyLabel = $"{newPublic}|{encrypted}|{keyName}",
            KeyPrefix = prefix,
            KeyHash = newHash,
            Environment = existing.Environment,
            Status = ApiKeyStatus.Active,
            ExpiresAtUtc = now.AddYears(1)
        };

        dbContext.ApiKeys.Add(newKey);

        // Regulatory Audit Log
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId,
            ActionType = "API_KEY_ROTATED",
            FieldName = "ApiKey",
            OldValue = $"Key {existing.KeyPrefix}•••• rotated. Grace Period: {graceHours}h (from Admin module setting) (Expires: {existing.ExpiresAtUtc:u})",
            NewValue = $"New active key {prefix}•••• [Name: {keyName}]",
            Reason = $"Key rotated with {graceHours}h grace period configured via Admin module API"
        });

        await dbContext.SaveChangesAsync(ct);

        return new MerchantApiKeyDto(
            newKey.Id,
            newKey.ApplicationId,
            envDisplay,
            newPublic,
            FormatMaskedSecret(newKey.KeyPrefix, newSecret),
            newSecret,
            newKey.Status,
            newKey.CreatedAtUtc,
            newKey.ExpiresAtUtc
        );
    }

    public async Task<int> ProcessAutomaticKeyRotationAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var processedCount = 0;

        // 1. Reconcile keys whose rotation grace period has expired
        var expiredGraceKeys = await dbContext.ApiKeys
            .Where(k => (k.Status == ApiKeyStatus.Rotated || k.Status == ApiKeyStatus.Active) && k.ExpiresAtUtc.HasValue && k.ExpiresAtUtc.Value <= now)
            .ToListAsync(ct);

        foreach (var key in expiredGraceKeys)
        {
            key.Status = ApiKeyStatus.Expired;
            key.UpdatedAtUtc = now;
            processedCount++;
        }

        if (expiredGraceKeys.Count > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        return processedCount;
    }

    /// <summary>
    /// Retrieves the API key rotation grace period set by the Admin module.
    /// Uses GET /api/v1/system-settings/{key} and GET /api/v1/system-settings from AdminApiClient
    /// to connect to the configured grace period in the Admin module settings,
    /// falling back to default grace period (24 hours) until configured.
    /// </summary>
    private async Task<int> GetAdminGracePeriodHoursAsync(CancellationToken ct = default)
    {
        string[] candidateKeys =
        [
            "api_key_rotation_grace_period_hours",
            "security.api_key_rotation_grace_period_hours",
            "security.api_key_grace_period_hours",
            "api_key_grace_period_hours",
            "developer.api_key_rotation_grace_period_hours",
            "merchant.api_key_rotation_grace_period_hours"
        ];

        try
        {
            if (adminApiClient is not null)
            {
                // 1. Check specific setting key via GET /api/v1/system-settings/{key}
                foreach (var key in candidateKeys)
                {
                    var setting = await adminApiClient.GetSystemSettingAsync(key, ct);
                    if (setting is not null && TryParseGracePeriodHours(setting.Value, out var hours))
                    {
                        return hours;
                    }
                }

                // 2. Query settings list via GET /api/v1/system-settings
                var allSettings = await adminApiClient.GetSystemSettingsAsync(null, ct);
                if (allSettings is { Count: > 0 })
                {
                    foreach (var key in candidateKeys)
                    {
                        var match = allSettings.FirstOrDefault(s => string.Equals(s.Key, key, StringComparison.OrdinalIgnoreCase));
                        if (match is not null && TryParseGracePeriodHours(match.Value, out var hours))
                        {
                            return hours;
                        }
                    }

                    var fallbackMatch = allSettings.FirstOrDefault(s =>
                        s.Key.Contains("grace_period", StringComparison.OrdinalIgnoreCase) &&
                        (s.Key.Contains("api_key", StringComparison.OrdinalIgnoreCase) || s.Key.Contains("apikey", StringComparison.OrdinalIgnoreCase)));

                    if (fallbackMatch is not null && TryParseGracePeriodHours(fallbackMatch.Value, out var fallbackHours))
                    {
                        return fallbackHours;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Admin module grace period could not be retrieved via AdminApiClient. Checking HTTP client fallback.");
        }

        // Direct HTTP fallback if adminApiClient was not available or encountered an issue
        try
        {
            var adminBaseUrl = configuration["Services:Admin"] ?? "http://localhost:7093";
            var client = httpClientFactory.CreateClient();
            client.BaseAddress = new Uri(adminBaseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(5);
            // The configured service-to-service key (a built-in value would only ever match a developer machine).
            var internalKey = configuration["Internal:ApiKey"];
            if (string.IsNullOrWhiteSpace(internalKey))
                internalKey = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
            if (!string.IsNullOrWhiteSpace(internalKey) && !client.DefaultRequestHeaders.Contains("X-Internal-Key"))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-Internal-Key", internalKey.Trim());
            }

            foreach (var key in candidateKeys)
            {
                var response = await client.GetAsync($"api/v1/system-settings/{key}", ct);
                if (!response.IsSuccessStatusCode)
                {
                    response = await client.GetAsync($"internal/v1/system-config/{key}", ct);
                }

                if (response.IsSuccessStatusCode)
                {
                    var content = await response.Content.ReadAsStringAsync(ct);
                    using var doc = JsonDocument.Parse(content);
                    if (doc.RootElement.TryGetProperty("data", out var dataProp))
                    {
                        if (dataProp.TryGetProperty("value", out var valProp) && TryParseGracePeriodHours(valProp.GetRawText(), out var hours))
                        {
                            return hours;
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Admin module grace period API not reached or not configured yet. Using default grace period.");
        }

        // Default grace period while waiting for Admin module API configuration
        return 24;
    }

    private static bool TryParseGracePeriodHours(string? rawValue, out int hours)
    {
        hours = 0;
        if (string.IsNullOrWhiteSpace(rawValue))
            return false;

        var trimmed = rawValue.Trim().Trim('"');
        if (int.TryParse(trimmed, out hours))
        {
            hours = Math.Clamp(hours, 0, 720);
            return true;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawValue);
            if (doc.RootElement.ValueKind == JsonValueKind.Number && doc.RootElement.TryGetInt32(out hours))
            {
                hours = Math.Clamp(hours, 0, 720);
                return true;
            }
            if (doc.RootElement.ValueKind == JsonValueKind.String && int.TryParse(doc.RootElement.GetString()?.Trim('"'), out hours))
            {
                hours = Math.Clamp(hours, 0, 720);
                return true;
            }
        }
        catch
        {
        }

        return false;
    }

    public async Task<MerchantApiKeyItemDto> RevokeMerchantKeyAsync(Guid userId, Guid keyId, RevokeMerchantApiKeyRequest? request = null, CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, ct);

        var existing = await dbContext.ApiKeys.FirstOrDefaultAsync(k => k.Id == keyId && k.ApplicationId == app.Id, ct);
        if (existing is null)
        {
            throw new DomainException(404, "api_key.not_found", "API key not found.");
        }

        var reason = !string.IsNullOrWhiteSpace(request?.Reason) ? request.Reason.Trim() : "Manual revocation via Merchant Portal";
        var now = DateTime.UtcNow;

        existing.Status = ApiKeyStatus.Revoked;
        existing.RevokedAtUtc = now;
        existing.RevokedReason = reason;
        existing.ExpiresAtUtc = now;
        existing.UpdatedAtUtc = now;

        // Regulatory Audit Log
        dbContext.MerchantAuditLogs.Add(new MerchantAuditLog
        {
            MerchantId = merchant.Id,
            ActorUserId = userId,
            ActionType = "API_KEY_REVOKED",
            FieldName = "ApiKey",
            OldValue = $"Active key {existing.KeyPrefix}••••",
            NewValue = $"REVOKED: {reason}",
            Reason = reason
        });

        await dbContext.SaveChangesAsync(ct);

        var envStr = existing.Environment == AppEnvironment.Production ? "Live" : "Test";
        var name = !string.IsNullOrWhiteSpace(existing.KeyLabel) && !existing.KeyLabel.Contains('|')
            ? existing.KeyLabel
            : (existing.KeyLabel.Contains('|') && existing.KeyLabel.Split('|').Length > 2 ? existing.KeyLabel.Split('|')[2] : $"{envStr} API Key");

        return new MerchantApiKeyItemDto(
            existing.Id,
            name,
            envStr,
            existing.KeyPrefix,
            $"{existing.KeyPrefix}••••••••••••••••••••••••••••••••",
            null,
            existing.Status,
            existing.CreatedAtUtc,
            existing.ExpiresAtUtc,
            existing.RevokedAtUtc,
            existing.LastUsedAtUtc,
            false,
            null
        );
    }

    public async Task<IReadOnlyList<ApiKeyDto>> ListAsync(Guid applicationId, CancellationToken ct = default)
    {
        var keys = await dbContext.ApiKeys
            .AsNoTracking()
            .Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(ct);

        return keys.Select(MapToDto).ToList();
    }

    public async Task<ApiKeyDto> CreateAsync(CreateApiKeyRequest request, CancellationToken ct = default)
    {
        var isSandbox = envContext.IsSandbox ||
                        string.Equals(request.Environment, "Sandbox", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(request.Environment, "Development", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(request.Environment, "Test", StringComparison.OrdinalIgnoreCase);

        var secretKey = ApiKeySecurity.GenerateSecretKey(isSandbox);
        var publicKey = ApiKeySecurity.GeneratePublicKey(isSandbox);
        var keyHash = ApiKeySecurity.HashKey(secretKey);
        var encrypted = StoredHint(secretKey);

        var entity = new ApiKey
        {
            ApplicationId = request.ApplicationId,
            KeyLabel = $"{publicKey}|{encrypted}",
            KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix,
            KeyHash = keyHash,
            Environment = isSandbox ? AppEnvironment.Development : AppEnvironment.Production,
            Status = ApiKeyStatus.Active,
            ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
        };

        dbContext.ApiKeys.Add(entity);
        await dbContext.SaveChangesAsync(ct);

        return new ApiKeyDto(
            entity.Id,
            entity.ApplicationId,
            entity.Environment.ToString(),
            publicKey,
            secretKey,
            entity.Status,
            entity.ExpiresAtUtc ?? DateTime.UtcNow.AddYears(1)
        );
    }

    public async Task<ApiKeyDto> RotateAsync(RotateApiKeyRequest request, CancellationToken ct = default)
    {
        var existing = await dbContext.ApiKeys.FirstOrDefaultAsync(x => x.Id == request.ApiKeyId, ct);
        if (existing is null)
        {
            throw new DomainException(404, "api_key.not_found", "API key not found.");
        }

        var adminGraceHours = await GetAdminGracePeriodHoursAsync(ct);
        var now = DateTime.UtcNow;

        existing.Status = ApiKeyStatus.Rotated;
        existing.ExpiresAtUtc = adminGraceHours > 0 ? now.AddHours(adminGraceHours) : now;
        existing.UpdatedAtUtc = now;

        var isSandbox = existing.Environment != AppEnvironment.Production;
        var newSecret = ApiKeySecurity.GenerateSecretKey(isSandbox);
        var newPublic = ApiKeySecurity.GeneratePublicKey(isSandbox);
        var encrypted = StoredHint(newSecret);

        var newKey = new ApiKey
        {
            ApplicationId = existing.ApplicationId,
            KeyLabel = $"{newPublic}|{encrypted}",
            KeyPrefix = isSandbox ? ApiKeySecurity.SecretTestPrefix : ApiKeySecurity.SecretLivePrefix,
            KeyHash = ApiKeySecurity.HashKey(newSecret),
            Environment = existing.Environment,
            Status = ApiKeyStatus.Active,
            ExpiresAtUtc = DateTime.UtcNow.AddYears(1)
        };

        dbContext.ApiKeys.Add(newKey);
        await dbContext.SaveChangesAsync(ct);

        return new ApiKeyDto(
            newKey.Id,
            newKey.ApplicationId,
            newKey.Environment.ToString(),
            newPublic,
            newSecret,
            newKey.Status,
            newKey.ExpiresAtUtc ?? DateTime.UtcNow.AddYears(1)
        );
    }

    public async Task<ApiKeyDto> RevokeAsync(Guid id, CancellationToken ct = default)
    {
        var existing = await dbContext.ApiKeys.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (existing is null)
        {
            throw new DomainException(404, "api_key.not_found", "API key not found.");
        }

        existing.Status = ApiKeyStatus.Revoked;
        existing.RevokedAtUtc = DateTime.UtcNow;
        existing.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);

        return MapToDto(existing);
    }

    public async Task<ApiKeyDto> ExpireAsync(Guid id, CancellationToken ct = default)
    {
        var existing = await dbContext.ApiKeys.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (existing is null)
        {
            throw new DomainException(404, "api_key.not_found", "API key not found.");
        }

        existing.Status = ApiKeyStatus.Expired;
        existing.ExpiresAtUtc = DateTime.UtcNow;
        existing.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);

        return MapToDto(existing);
    }

    private async Task<Merchant> GetMerchantForUserAsync(Guid userId, CancellationToken ct)
    {
        if (userId != Guid.Empty)
        {
            var merchantUser = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);

            if (merchantUser?.MerchantId != null)
            {
                var merchantById = await dbContext.Merchants
                    .FirstOrDefaultAsync(m => m.Id == merchantUser.MerchantId.Value, ct);

                if (merchantById != null)
                {
                    return merchantById;
                }
            }
        }

        throw new DomainException(404, "merchant.not_found", "No active merchant association found for this user.");
    }

    private async Task<DeveloperApplication> GetOrCreateDefaultAppForMerchantAsync(Merchant merchant, CancellationToken ct)
    {
        var dev = await dbContext.Developers
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);

        if (dev == null)
        {
            dev = new DeveloperEntity
            {
                Id = merchant.Id,
                Email = !string.IsNullOrWhiteSpace(merchant.SupportEmail)
                    ? merchant.SupportEmail
                    : $"{merchant.Name.ToLowerInvariant().Replace(" ", "")}@merchant.AllTech.et",
                FullName = merchant.TradingName ?? merchant.Name,
                CompanyName = merchant.LegalName ?? merchant.Name,
                Status = DeveloperStatus.Verified,
                VerifiedAtUtc = DateTime.UtcNow
            };
            dbContext.Developers.Add(dev);
            await dbContext.SaveChangesAsync(ct);
        }

        var app = await dbContext.Applications
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id && a.IsActive, ct);

        if (app == null)
        {
            app = new DeveloperApplication
            {
                DeveloperId = dev.Id,
                Name = $"{merchant.TradingName ?? merchant.Name} Primary App",
                ApplicationType = "Web",
                Environment = AppEnvironment.Development,
                IsActive = true
            };
            dbContext.Applications.Add(app);
            await dbContext.SaveChangesAsync(ct);
        }

        return app;
    }

    /// <summary>Masks a key for display from either the secret itself (just created) or its stored hint.</summary>
    private static string FormatMaskedSecret(string prefix, string? secretOrHint)
    {
        var lastFour = secretOrHint switch
        {
            null or "" => null,
            _ when secretOrHint.StartsWith(HintPrefix, StringComparison.Ordinal) && secretOrHint.Length == HintPrefix.Length + 4
                => secretOrHint[HintPrefix.Length..],
            _ when !secretOrHint.StartsWith(HintPrefix, StringComparison.Ordinal) && !secretOrHint.StartsWith("v2:", StringComparison.Ordinal) && secretOrHint.Length >= 4
                && (secretOrHint.StartsWith(ApiKeySecurity.SecretLivePrefix, StringComparison.Ordinal) || secretOrHint.StartsWith(ApiKeySecurity.SecretTestPrefix, StringComparison.Ordinal))
                => secretOrHint[^4..],
            _ => null
        };
        return lastFour is null
            ? $"{prefix}••••••••••••••••••••••••••••••••"
            : $"{prefix}••••••••••••••••••••••••{lastFour}";
    }

    /// <summary>
    /// What is kept in the key's label instead of the secret: its last four characters, enough to
    /// recognise a key in a list and useless for authentication. The secret itself is returned once
    /// (on creation or rotation) and only its hash (KeyHash) is stored.
    /// </summary>
    public const string HintPrefix = "last4:";

    public static string StoredHint(string secret) => HintPrefix + secret[^4..];

    private static ApiKeyDto MapToDto(ApiKey entity)
    {
        var isSandbox = entity.Environment != AppEnvironment.Production;
        string publicKey;

        if (entity.KeyLabel.Contains('|'))
        {
            publicKey = entity.KeyLabel.Split('|')[0];
        }
        else if (entity.KeyLabel.StartsWith("pk_"))
        {
            publicKey = entity.KeyLabel;
        }
        else
        {
            var prefix = isSandbox ? ApiKeySecurity.PublicTestPrefix : ApiKeySecurity.PublicLivePrefix;
            publicKey = $"{prefix}{entity.ApplicationId:N}";
        }

        return new ApiKeyDto(
            entity.Id,
            entity.ApplicationId,
            entity.Environment.ToString(),
            publicKey,
            $"{entity.KeyPrefix}************************",
            entity.Status,
            entity.ExpiresAtUtc ?? DateTime.UtcNow
        );
    }
}