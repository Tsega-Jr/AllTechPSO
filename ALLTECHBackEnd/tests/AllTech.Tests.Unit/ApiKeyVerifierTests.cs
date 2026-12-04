using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using AllTech.Shared.Enums;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

/// <summary>Only a merchant's active secret key, in its own mode, identifies the merchant to the Payment API.</summary>
public class ApiKeyVerifierTests
{
    private sealed record Harness(MerchantDbContext Db, ApiKeyVerifier Verifier, Merchant Merchant, DeveloperApplication TestApp);

    private static async Task<Harness> CreateAsync(MerchantStatus status = MerchantStatus.Active)
    {
        var db = new MerchantDbContext(new DbContextOptionsBuilder<MerchantDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var merchant = new Merchant { Name = "Shop PLC", Status = status };
        db.Merchants.Add(merchant);
        db.Developers.Add(new Developer { Id = merchant.Id, Email = "dev@shop.test", FullName = "Shop" });
        var testApp = new DeveloperApplication { DeveloperId = merchant.Id, Name = "Test", Environment = AppEnvironment.Development };
        db.Applications.Add(testApp);
        await db.SaveChangesAsync();
        return new Harness(db, new ApiKeyVerifier(db), merchant, testApp);
    }

    private static async Task AddKeyAsync(Harness h, string secret, ApiKeyStatus status = ApiKeyStatus.Active, DateTime? expires = null, Guid? app = null)
    {
        h.Db.ApiKeys.Add(new ApiKey
        {
            ApplicationId = app ?? h.TestApp.Id,
            KeyLabel = "Server",
            KeyPrefix = secret[..8],
            KeyHash = ApiKeySecurity.HashKey(secret),
            Environment = AppEnvironment.Development,
            Status = status,
            ExpiresAtUtc = expires
        });
        await h.Db.SaveChangesAsync();
    }

    [Fact]
    public async Task ActiveSecretKeyIdentifiesItsMerchantAndMode()
    {
        var h = await CreateAsync();
        await AddKeyAsync(h, "sk_test_valid_secret_123");

        var verified = await h.Verifier.VerifyAsync("sk_test_valid_secret_123");

        Assert.NotNull(verified);
        Assert.Equal(h.Merchant.Id, verified!.MerchantId);
        Assert.True(verified.IsSandbox);
        Assert.NotNull((await h.Db.ApiKeys.SingleAsync()).LastUsedAtUtc);
    }

    [Theory]
    [InlineData(ApiKeyStatus.Revoked)]
    [InlineData(ApiKeyStatus.Rotated)]
    [InlineData(ApiKeyStatus.Expired)]
    public async Task InactiveKeysAreRefused(ApiKeyStatus status)
    {
        var h = await CreateAsync();
        await AddKeyAsync(h, "sk_test_old_secret_123", status);

        Assert.Null(await h.Verifier.VerifyAsync("sk_test_old_secret_123"));
    }

    [Fact]
    public async Task ExpiredKeyIsRefused()
    {
        var h = await CreateAsync();
        await AddKeyAsync(h, "sk_test_expired_123", expires: DateTime.UtcNow.AddMinutes(-1));

        Assert.Null(await h.Verifier.VerifyAsync("sk_test_expired_123"));
    }

    [Fact]
    public async Task PublishableAndUnknownKeysAreRefused()
    {
        var h = await CreateAsync();
        await AddKeyAsync(h, "pk_test_publishable_123");

        Assert.Null(await h.Verifier.VerifyAsync("pk_test_publishable_123"));
        Assert.Null(await h.Verifier.VerifyAsync("sk_test_never_issued"));
        Assert.Null(await h.Verifier.VerifyAsync(""));
    }

    [Fact]
    public async Task ALivePrefixOnATestApplicationsKeyIsRefused()
    {
        var h = await CreateAsync();
        await AddKeyAsync(h, "sk_live_on_test_app_123");

        Assert.Null(await h.Verifier.VerifyAsync("sk_live_on_test_app_123"));
    }

    [Fact]
    public async Task SuspendedMerchantsKeyIsRefused()
    {
        var h = await CreateAsync(MerchantStatus.Suspended);
        await AddKeyAsync(h, "sk_test_suspended_123");

        Assert.Null(await h.Verifier.VerifyAsync("sk_test_suspended_123"));
    }
}
