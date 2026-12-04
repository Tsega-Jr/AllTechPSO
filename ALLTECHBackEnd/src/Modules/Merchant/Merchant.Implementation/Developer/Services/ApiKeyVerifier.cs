using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Shared.Enums;
using AllTech.Shared.Security;

namespace AllTech.Merchants.Implementation.Developer.Services;

/// <summary>Who a verified secret API key belongs to.</summary>
public sealed record VerifiedApiKey(Guid KeyId, Guid MerchantId, bool IsSandbox);

public sealed record VerifyApiKeyRequest(string ApiKey);

/// <summary>
/// Checks a merchant's secret API key (sk_test_… / sk_live_…) for other modules: only its hash is
/// stored, so the key is hashed and looked up. Publishable keys (pk_…) never authenticate a server call.
/// </summary>
public sealed class ApiKeyVerifier(MerchantDbContext dbContext)
{
    private static readonly TimeSpan LastUsedResolution = TimeSpan.FromMinutes(5);

    public async Task<VerifiedApiKey?> VerifyAsync(string? apiKey, CancellationToken ct = default)
    {
        apiKey = apiKey?.Trim();
        if (string.IsNullOrEmpty(apiKey) ||
            !apiKey.StartsWith("sk_", StringComparison.Ordinal) ||
            !ApiKeySecurity.TryDetermineEnvironment(apiKey, out var prefixSandbox))
        {
            return null;
        }

        var hash = ApiKeySecurity.HashKey(apiKey);
        var key = await dbContext.ApiKeys.FirstOrDefaultAsync(k => k.KeyHash == hash, ct);
        if (key is null || key.Status != ApiKeyStatus.Active ||
            (key.ExpiresAtUtc is DateTime expires && expires <= DateTime.UtcNow))
        {
            return null;
        }

        var app = await dbContext.Applications.AsNoTracking().FirstOrDefaultAsync(a => a.Id == key.ApplicationId && a.IsActive, ct);
        if (app is null)
        {
            return null;
        }

        // The key's mode is what its prefix says; a stored key whose prefix disagrees with its
        // application's mode is inconsistent data and is refused rather than guessed.
        var appSandbox = app.Environment != AppEnvironment.Production;
        if (appSandbox != prefixSandbox)
        {
            return null;
        }

        // Developers created for a merchant share the merchant's id; older ones are matched by email,
        // the same way the portal links them.
        var developer = await dbContext.Developers.AsNoTracking().FirstOrDefaultAsync(d => d.Id == app.DeveloperId, ct);
        if (developer is null)
        {
            return null;
        }

        var merchant = await dbContext.Merchants.AsNoTracking().FirstOrDefaultAsync(m => m.Id == developer.Id, ct)
            ?? await dbContext.Merchants.AsNoTracking().FirstOrDefaultAsync(m => (m.SupportEmail ?? m.Name) == developer.Email, ct);
        if (merchant is null || merchant.Status is not (MerchantStatus.Active or MerchantStatus.Approved))
        {
            return null;
        }

        if (key.LastUsedAtUtc is null || DateTime.UtcNow - key.LastUsedAtUtc > LastUsedResolution)
        {
            key.LastUsedAtUtc = DateTime.UtcNow;
            await dbContext.SaveChangesAsync(ct);
        }

        return new VerifiedApiKey(key.Id, merchant.Id, prefixSandbox);
    }
}
