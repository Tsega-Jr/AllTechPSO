using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

/// <summary>
/// Real event deliveries (made by the Payment module) appear in the merchant portal's delivery
/// history, and can be resent from there with the same headers and the merchant's own secret.
/// </summary>
public class WebhookDeliveryHistoryTests
{
    private sealed class Recorder : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed record Harness(MerchantDbContext Db, WebhookService Webhooks, Guid MerchantId, Guid UserId, WebhookEndpoint Endpoint, Recorder Http);

    private static async Task<Harness> CreateAsync()
    {
        var db = new MerchantDbContext(new DbContextOptionsBuilder<MerchantDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var cipher = new WebhookSecretCipher(RandomNumberGenerator.GetBytes(32));
        var merchant = new Merchant { Name = "Shop PLC", Status = MerchantStatus.Active };
        var userId = Guid.NewGuid();
        db.Merchants.Add(merchant);
        db.MerchantUsers.Add(new MerchantUser { MerchantId = merchant.Id, UserId = userId, Email = "dev@shop.test", Status = MerchantUserStatus.Active });
        db.Developers.Add(new Developer { Id = merchant.Id, Email = "dev@shop.test", FullName = "Shop" });
        var app = new DeveloperApplication { DeveloperId = merchant.Id, Name = "Live", Environment = AppEnvironment.Production };
        db.Applications.Add(app);
        var endpoint = new WebhookEndpoint { ApplicationId = app.Id, Url = "https://shop.example.com/AllTech", SecretHash = $"hash|{cipher.Encrypt("whsec_live_shop")}" };
        db.WebhookEndpoints.Add(endpoint);
        await db.SaveChangesAsync();

        var http = new Recorder();
        return new Harness(db, new WebhookService(db, new FakeEnvironmentContext(isSandbox: false), new Clients(http), cipher), merchant.Id, userId, endpoint, http);
    }

    private static InternalWebhookDeliveryReport Report(Harness h, Guid deliveryId, int attempt, bool success, bool willRetry, int? status)
        => new(deliveryId, h.MerchantId, h.Endpoint.Id, "evt_abc123", "payment.succeeded",
            """{"id":"evt_abc123","type":"payment.succeeded","livemode":true,"data":{"amount":1000}}""",
            attempt, success, willRetry, status, status is null ? "Connection refused" : $"HTTP {status}", 120,
            DateTime.UtcNow, willRetry ? DateTime.UtcNow.AddMinutes(1) : null);

    [Fact]
    public async Task ReportedAttemptsShowUpInThePortalHistory()
    {
        var h = await CreateAsync();
        var deliveryId = Guid.NewGuid();

        Assert.True(await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 1, success: false, willRetry: true, status: 503)));
        var afterFirst = Assert.Single(await h.Webhooks.GetMerchantDeliveriesAsync(h.UserId));
        Assert.Equal("Retrying", afterFirst.Status);
        Assert.Equal("payment.succeeded", afterFirst.EventType);
        Assert.Equal("https://shop.example.com/AllTech", afterFirst.EndpointUrl);

        Assert.True(await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 2, success: true, willRetry: false, status: 200)));
        var detail = await h.Webhooks.GetMerchantDeliveryDetailAsync(h.UserId, deliveryId);
        Assert.Equal("Succeeded", detail.Status);
        Assert.Equal(2, detail.AttemptCount);
        Assert.Equal(2, detail.Attempts!.Count);
        Assert.NotNull(detail.CompletedAtUtc);
    }

    [Fact]
    public async Task ReportingTheSameAttemptTwiceIsHarmless()
    {
        var h = await CreateAsync();
        var deliveryId = Guid.NewGuid();

        await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 1, success: true, willRetry: false, status: 200));
        await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 1, success: true, willRetry: false, status: 200));

        Assert.Single(await h.Db.WebhookDeliveries.ToListAsync());
        Assert.Single(await h.Db.WebhookDeliveryAttempts.ToListAsync());
    }

    [Fact]
    public async Task AnotherMerchantsEndpointIsNotRecorded()
    {
        var h = await CreateAsync();
        var report = Report(h, Guid.NewGuid(), 1, success: true, willRetry: false, status: 200) with { MerchantId = Guid.NewGuid() };

        Assert.False(await h.Webhooks.RecordDeliveryAttemptAsync(report));
        Assert.Empty(await h.Db.WebhookDeliveries.ToListAsync());
    }

    [Fact]
    public async Task ResendUsesTheOriginalEventIdAndTheMerchantsSecret()
    {
        var h = await CreateAsync();
        var deliveryId = Guid.NewGuid();
        await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 1, success: false, willRetry: false, status: 500));

        await h.Webhooks.RetryMerchantDeliveryAsync(h.UserId, deliveryId);

        var (request, body) = Assert.Single(h.Http.Sent);
        Assert.Equal("evt_abc123", request.Headers.GetValues("X-Event-Id").Single());
        Assert.Equal("payment.succeeded", request.Headers.GetValues("X-Event-Type").Single());
        Assert.True(WebhookSecurity.VerifySignature(body, request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_shop"));
    }

    [Fact]
    public async Task ResendRefusesWhenTheSecretWasRevoked()
    {
        var h = await CreateAsync();
        var deliveryId = Guid.NewGuid();
        await h.Webhooks.RecordDeliveryAttemptAsync(Report(h, deliveryId, 1, success: false, willRetry: false, status: 500));
        h.Endpoint.SecretHash = "REVOKED";
        await h.Db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => h.Webhooks.RetryMerchantDeliveryAsync(h.UserId, deliveryId));

        Assert.Equal("webhook.secret_unavailable", ex.Code);
        Assert.Empty(h.Http.Sent); // never signed with a made-up secret
    }
}
