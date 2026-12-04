using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using AllTech.Shared.Enums;

namespace AllTech.Tests.Unit;

/// <summary>What the Merchant module hands the Payment module so events reach registered endpoints.</summary>
public class WebhookEndpointsForDeliveryTests
{
    private sealed class NoHttp : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => throw new InvalidOperationException("No HTTP expected.");
    }

    [Fact]
    public async Task ReturnsEachEndpointWithItsModeSubscriptionsAndUsableSecret()
    {
        var db = new MerchantDbContext(new DbContextOptionsBuilder<MerchantDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cipher = new WebhookSecretCipher(RandomNumberGenerator.GetBytes(32));
        var merchant = new Merchant { Name = "Shop PLC", Status = MerchantStatus.Active };
        db.Merchants.Add(merchant);
        db.Developers.Add(new Developer { Id = merchant.Id, Email = "dev@shop.test", FullName = "Shop" });
        var liveApp = new DeveloperApplication { DeveloperId = merchant.Id, Name = "Live", Environment = AppEnvironment.Production };
        var testApp = new DeveloperApplication { DeveloperId = merchant.Id, Name = "Test", Environment = AppEnvironment.Development };
        db.Applications.AddRange(liveApp, testApp);

        var live = new WebhookEndpoint { ApplicationId = liveApp.Id, Url = "https://shop.example.com/live", SecretHash = $"hash|{cipher.Encrypt("whsec_live_abc")}" };
        var test = new WebhookEndpoint { ApplicationId = testApp.Id, Url = "https://shop.example.com/test", SecretHash = $"hash|{cipher.Encrypt("whsec_test_abc")}" };
        var revoked = new WebhookEndpoint { ApplicationId = liveApp.Id, Url = "https://shop.example.com/old", SecretHash = "REVOKED" };
        db.WebhookEndpoints.AddRange(live, test, revoked);
        db.WebhookSubscriptions.Add(new WebhookSubscription { WebhookEndpointId = live.Id, EventType = WebhookEventType.PaymentSucceeded });
        db.WebhookSubscriptions.Add(new WebhookSubscription { WebhookEndpointId = live.Id, EventType = WebhookEventType.PaymentFailed, IsActive = false });

        var otherMerchant = new Merchant { Name = "Other", Status = MerchantStatus.Active };
        db.Merchants.Add(otherMerchant);
        await db.SaveChangesAsync();

        var service = new WebhookService(db, new FakeEnvironmentContext(isSandbox: false), new NoHttp(), cipher);
        var endpoints = await service.GetEndpointsForDeliveryAsync(merchant.Id);

        Assert.Equal(3, endpoints.Count);
        var liveDto = endpoints.Single(e => e.Id == live.Id);
        Assert.False(liveDto.IsSandbox);
        Assert.Equal("whsec_live_abc", liveDto.SigningSecret);
        Assert.Equal(["PaymentSucceeded"], liveDto.Events); // inactive subscription left out
        var testDto = endpoints.Single(e => e.Id == test.Id);
        Assert.True(testDto.IsSandbox);
        Assert.Equal("whsec_test_abc", testDto.SigningSecret);
        Assert.Empty(testDto.Events); // every event
        Assert.Null(endpoints.Single(e => e.Id == revoked.Id).SigningSecret);

        Assert.Empty(await service.GetEndpointsForDeliveryAsync(otherMerchant.Id));
        Assert.Empty(await service.GetEndpointsForDeliveryAsync(Guid.NewGuid()));
    }
}
