using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

/// <summary>
/// API secret keys are shown once (on creation or rotation) and never stored: only their hash
/// authenticates, and only a last-four hint is kept for display.
/// </summary>
public class ApiKeyHashOnlyTests
{
    private sealed class NoAdmin : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private sealed class Factory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new NoAdmin()) { BaseAddress = new Uri("http://admin.test/") };
    }

    private static async Task<(MerchantDbContext Db, ApiKeyService Keys, Guid UserId)> HarnessAsync()
    {
        var db = new MerchantDbContext(new DbContextOptionsBuilder<MerchantDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var merchant = new Merchant { Name = "Shop PLC", TradingName = "Shop", Status = MerchantStatus.Active };
        var userId = Guid.NewGuid();
        db.Merchants.Add(merchant);
        db.MerchantUsers.Add(new MerchantUser { MerchantId = merchant.Id, UserId = userId, Email = "owner@shop.test", Status = MerchantUserStatus.Active });
        await db.SaveChangesAsync();

        var keys = new ApiKeyService(db, new FakeEnvironmentContext(isSandbox: false), new ConfigurationBuilder().Build(),
            new Factory(), NullLogger<ApiKeyService>.Instance);
        return (db, keys, userId);
    }

    [Fact]
    public async Task NewKeyIsShownOnceAndOnlyItsHashIsKept()
    {
        var (db, keys, user) = await HarnessAsync();

        var created = await keys.GetActiveKeyForMerchantAsync(user, "Live");
        var later = await keys.GetActiveKeyForMerchantAsync(user, "Live");

        Assert.StartsWith("sk_live_", created.SecretKey);
        Assert.Null(later.SecretKey);
        Assert.EndsWith(created.SecretKey![^4..], later.SecretKeyMasked);

        var stored = await db.ApiKeys.SingleAsync();
        Assert.Equal(ApiKeySecurity.HashKey(created.SecretKey), stored.KeyHash);
        Assert.DoesNotContain(created.SecretKey, stored.KeyLabel);
        Assert.Contains(ApiKeyService.HintPrefix, stored.KeyLabel);
    }

    [Fact]
    public async Task RotationShowsTheNewSecretOnce()
    {
        var (db, keys, user) = await HarnessAsync();
        var original = await keys.GetActiveKeyForMerchantAsync(user, "Live");

        var rotated = await keys.RegenerateKeyForMerchantAsync(user, "Live");
        var afterwards = await keys.GetActiveKeyForMerchantAsync(user, "Live");

        Assert.NotEqual(original.SecretKey, rotated.SecretKey);
        Assert.StartsWith("sk_live_", rotated.SecretKey);
        Assert.Null(afterwards.SecretKey);
        Assert.All(await db.ApiKeys.ToListAsync(), k => Assert.DoesNotContain("sk_live_", k.KeyLabel));
    }

    [Fact]
    public async Task RegeneratingThePublicKeyNeitherRevealsNorReplacesTheSecret()
    {
        var (db, keys, user) = await HarnessAsync();
        var original = await keys.GetActiveKeyForMerchantAsync(user, "Live");
        var hashBefore = (await db.ApiKeys.AsNoTracking().SingleAsync()).KeyHash;

        var result = await keys.RegeneratePublicKeyForMerchantAsync(user, "Live");

        Assert.Null(result.SecretKey);
        Assert.NotEqual(original.PublicKey, result.PublicKey);
        Assert.EndsWith(original.SecretKey![^4..], result.SecretKeyMasked);
        Assert.Equal(hashBefore, (await db.ApiKeys.AsNoTracking().SingleAsync()).KeyHash);
    }

    [Fact]
    public async Task ListsShowOnlyMaskedKeys()
    {
        var (_, keys, user) = await HarnessAsync();
        var created = await keys.GetActiveKeyForMerchantAsync(user, "Live");

        var list = await keys.ListMerchantKeysAsync(user, "Live");

        var item = Assert.Single(list.Where(k => k.Environment == "Live"));
        Assert.DoesNotContain(created.SecretKey!, item.SecretKeyMasked);
        Assert.EndsWith(created.SecretKey![^4..], item.SecretKeyMasked);
    }
}
