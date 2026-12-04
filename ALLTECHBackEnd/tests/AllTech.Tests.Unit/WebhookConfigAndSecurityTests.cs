using System.Net;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.Constants;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Security;
using Xunit;

namespace AllTech.Tests.Unit;

public class WebhookConfigAndSecurityTests
{
    private class FakeEnvironmentContext(AppEnvironment current = AppEnvironment.Production, bool isSandbox = false) : IEnvironmentContext
    {
        public AppEnvironment Current { get; } = current;
        public bool IsSandbox { get; } = isSandbox;
    }

    private class FakeHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private static MerchantDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<MerchantDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new MerchantDbContext(options);
    }

    private static async Task<(MerchantDbContext Db, WebhookService Service, Guid UserId, Guid MerchantId)> CreateTestSetupAsync(
        bool isSandbox = false,
        AppEnvironment env = AppEnvironment.Production)
    {
        var db = CreateInMemoryDb();
        var envContext = new FakeEnvironmentContext(env, isSandbox);
        var httpFactory = new FakeHttpClientFactory();
        var service = new WebhookService(db, envContext, httpFactory,
            new AllTech.Merchants.Implementation.Developer.Services.WebhookSecretCipher(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)));

        var userId = Guid.NewGuid();
        var merchantId = Guid.NewGuid();

        var merchant = new Merchant
        {
            Id = merchantId,
            Name = "Amanuel Tech Corp",
            TradingName = "Amanuel Shop",
            SupportEmail = "support@amanuelshop.et",
            Status = MerchantStatus.Active
        };
        var merchantUser = new MerchantUser
        {
            UserId = userId,
            MerchantId = merchantId,
            Status = MerchantUserStatus.Active,
            Email = "owner@amanuelshop.et",
            Role = MerchantUserRole.Owner
        };

        db.Merchants.Add(merchant);
        db.MerchantUsers.Add(merchantUser);
        await db.SaveChangesAsync();

        return (db, service, userId, merchantId);
    }

    [Fact]
    public async Task ShowOncePolicy_SecretExposedOnCreate_HiddenOnGetListings()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        // 1. Create endpoint
        var request = new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/webhook",
            EventTypes: ["PaymentSucceeded", "PaymentFailed"],
            Description: "Local Development Receiver",
            Environment: "Test"
        );

        var created = await service.CreateMerchantEndpointAsync(userId, request);

        // Plaintext secret revealed ONCE on creation
        Assert.NotNull(created.SigningSecret);
        Assert.StartsWith("whsec_test_", created.SigningSecret);
        Assert.Equal("ACTIVE", created.Status);

        // 2. Fetch via GET listing
        var listings = await service.GetMerchantEndpointsAsync(userId, "Test");

        Assert.NotEmpty(listings);
        var listed = listings.First(e => e.Id == created.Id);

        // CRITICAL: Plaintext secret MUST NOT be revealed on GET
        Assert.Null(listed.SigningSecret);
        Assert.Contains("••••", listed.SigningSecretMasked);
    }

    [Theory]
    [InlineData("https://10.0.0.1/webhook")]
    [InlineData("https://10.255.0.1/notify")]
    [InlineData("https://172.16.0.1/events")]
    [InlineData("https://172.31.255.254/events")]
    [InlineData("https://192.168.1.100/callback")]
    [InlineData("https://192.168.0.1/callback")]
    public async Task ValidateWebhookUrl_ShouldBlockPrivateIPv4Ranges(string privateUrl)
    {
        var (_, service, userId, _) = await CreateTestSetupAsync(isSandbox: false, env: AppEnvironment.Production);

        var request = new CreateMerchantWebhookRequest(Url: privateUrl);

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateMerchantEndpointAsync(userId, request));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("webhook.ssrf_detected", ex.Code);
    }

    [Fact]
    public async Task ValidateWebhookUrl_ShouldBlockCloudMetadataIp()
    {
        var (_, service, userId, _) = await CreateTestSetupAsync(isSandbox: false, env: AppEnvironment.Production);

        var metadataUrl = "https://169.254.169.254/latest/meta-data";
        var request = new CreateMerchantWebhookRequest(Url: metadataUrl);

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateMerchantEndpointAsync(userId, request));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("webhook.ssrf_detected", ex.Code);
    }

    [Fact]
    public async Task ValidateWebhookUrl_ShouldBlockLoopbackInProduction()
    {
        var (_, service, userId, _) = await CreateTestSetupAsync(isSandbox: false, env: AppEnvironment.Production);

        var loopbackUrl = "https://127.0.0.1/webhook";
        var request = new CreateMerchantWebhookRequest(Url: loopbackUrl);

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateMerchantEndpointAsync(userId, request));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("webhook.ssrf_detected", ex.Code);
    }

    [Fact]
    public async Task UpdateMerchantEndpoint_ShouldModifyUrlAndSubscriptions()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/v1/webhook",
            EventTypes: ["PaymentSucceeded"]
        ));

        var updateRequest = new UpdateMerchantWebhookRequest(
            Url: "http://localhost:8080/v2/webhook",
            Description: "Updated ERP Listener",
            EventTypes: ["PaymentFailed", "RefundSucceeded"]
        );

        var updated = await service.UpdateMerchantEndpointAsync(userId, created.Id, updateRequest);

        Assert.Equal("http://localhost:8080/v2/webhook", updated.Url);
        Assert.Equal("Updated ERP Listener", updated.Description);
        Assert.Null(updated.SigningSecret); // Secret not revealed on update
        Assert.Contains(EventCatalog.PaymentFailed, updated.EventTypes);
        Assert.Contains(EventCatalog.RefundCompleted, updated.EventTypes);
        Assert.DoesNotContain(EventCatalog.PaymentSucceeded, updated.EventTypes);
    }

    [Fact]
    public async Task ToggleMerchantEndpointStatus_ShouldPauseAndResume()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/events"
        ));
        Assert.Equal("ACTIVE", created.Status);

        // Pause
        var paused = await service.ToggleMerchantEndpointStatusAsync(userId, created.Id, new ToggleWebhookEndpointStatusRequest(false));
        Assert.Equal("INACTIVE", paused.Status);

        var dbEndpoint = await db.WebhookEndpoints.FindAsync(created.Id);
        Assert.False(dbEndpoint!.IsActive);

        // Resume
        var resumed = await service.ToggleMerchantEndpointStatusAsync(userId, created.Id, new ToggleWebhookEndpointStatusRequest(true));
        Assert.Equal("ACTIVE", resumed.Status);
        Assert.True(dbEndpoint.IsActive);
    }

    [Fact]
    public async Task RevokeMerchantEndpointSecret_ShouldInvalidateAndDeactivate()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/events"
        ));

        var revoked = await service.RevokeMerchantEndpointSecretAsync(userId, created.Id);
        Assert.True(revoked);

        var dbEndpoint = await db.WebhookEndpoints.FindAsync(created.Id);
        Assert.False(dbEndpoint!.IsActive);
        Assert.Equal("REVOKED", dbEndpoint.SecretHash);
    }

    [Fact]
    public async Task RetryAsync_InactiveEndpoint_ShouldThrowDomainException()
    {
        var (db, service, _, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var endpoint = new WebhookEndpoint
        {
            ApplicationId = Guid.NewGuid(),
            Url = "http://localhost:8080/webhook",
            SecretHash = "hash|encrypted",
            IsActive = false // Disabled
        };
        db.WebhookEndpoints.Add(endpoint);

        var delivery = new WebhookDelivery
        {
            WebhookEndpointId = endpoint.Id,
            EventType = WebhookEventType.PaymentSucceeded,
            Status = WebhookDeliveryStatus.Failed,
            AttemptCount = 1
        };
        db.WebhookDeliveries.Add(delivery);
        await db.SaveChangesAsync();

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.RetryAsync(delivery.Id));
        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("webhook.endpoint_inactive", ex.Code);
    }

    [Fact]
    public async Task GetSupportedEventsAsync_ShouldReturnCatalogEventsWithPayloads()
    {
        var (_, service, _, _) = await CreateTestSetupAsync();

        var events = await service.GetSupportedEventsAsync();

        Assert.NotEmpty(events);
        Assert.Contains(events, e => e.Code == EventCatalog.PaymentSucceeded);
        Assert.Contains(events, e => e.Code == EventCatalog.PaymentFailed);
        Assert.Contains(events, e => e.Code == EventCatalog.RefundCompleted);
        Assert.Contains(events, e => e.Code == EventCatalog.SettlementPaid);

        foreach (var evt in events)
        {
            Assert.False(string.IsNullOrWhiteSpace(evt.Name));
            Assert.False(string.IsNullOrWhiteSpace(evt.Category));
            Assert.False(string.IsNullOrWhiteSpace(evt.Description));
            Assert.False(string.IsNullOrWhiteSpace(evt.SamplePayloadJson));
            Assert.Contains(evt.Code, evt.SamplePayloadJson);
        }
    }

    [Fact]
    public async Task UpdateSubscriptionsAsync_ShouldUpdateEventSubscriptionsInDb()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/webhook"
        ));

        var updated = await service.UpdateSubscriptionsAsync(userId, created.Id, new UpdateWebhookSubscriptionsRequest(
            [EventCatalog.PaymentFailed, EventCatalog.SettlementPaid]
        ));

        Assert.Contains(EventCatalog.PaymentFailed, updated.EventTypes);
        Assert.Contains(EventCatalog.SettlementPaid, updated.EventTypes);
        Assert.DoesNotContain(EventCatalog.PaymentSucceeded, updated.EventTypes);

        var dbSubs = await db.WebhookSubscriptions
            .Where(s => s.WebhookEndpointId == created.Id && s.IsActive)
            .ToListAsync();

        Assert.Equal(2, dbSubs.Count);
        Assert.Contains(dbSubs, s => s.EventType == WebhookEventType.PaymentFailed);
        Assert.Contains(dbSubs, s => s.EventType == WebhookEventType.SettlementPaid);
    }

    [Fact]
    public async Task UpdateSubscriptionsAsync_InvalidEvent_ShouldThrowDomainException()
    {
        var (_, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/webhook"
        ));

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateSubscriptionsAsync(userId, created.Id, new UpdateWebhookSubscriptionsRequest(["unknown.event.name"])));

        Assert.Equal(400, ex.StatusCode);
        Assert.Equal("webhook.invalid_event", ex.Code);
    }

    [Fact]
    public async Task UpdateSubscriptionsAsync_UnauthorizedMerchant_ShouldThrowNotFound()
    {
        var (_, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var otherUserId = Guid.NewGuid();
        var fakeEndpointId = Guid.NewGuid();

        var ex = await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateSubscriptionsAsync(otherUserId, fakeEndpointId, new UpdateWebhookSubscriptionsRequest([EventCatalog.PaymentSucceeded])));

        Assert.Equal(404, ex.StatusCode);
    }

    [Fact]
    public void MaskSensitivePayload_ShouldRedactSecretsAndCards()
    {
        var json = """
        {
          "id": "evt_123",
          "apiKey": "sec_live_abcdef123456",
          "webhookSecret": "whsec_live_999888777666",
          "customer": {
            "name": "Abebe",
            "cardNumber": "4111222233334444",
            "cvv": "987"
          }
        }
        """;

        var masked = WebhookSecurity.MaskSensitivePayload(json);

        Assert.DoesNotContain("sec_live_abcdef123456", masked);
        Assert.DoesNotContain("4111222233334444", masked);
        Assert.DoesNotContain("987", masked);
        Assert.Contains("••••", masked);
        Assert.Contains("Abebe", masked);
    }

    [Fact]
    public async Task GetMerchantDeliveriesAsync_ShouldReturnScopedDeliveriesWithMaskedPayload()
    {
        var (db, service, userId, _) = await CreateTestSetupAsync(isSandbox: true, env: AppEnvironment.Development);

        var created = await service.CreateMerchantEndpointAsync(userId, new CreateMerchantWebhookRequest(
            Url: "http://localhost:8080/webhook"
        ));

        var delivery = new WebhookDelivery
        {
            WebhookEndpointId = created.Id,
            EventType = WebhookEventType.PaymentSucceeded,
            CorrelationId = "corr-test-01",
            PayloadJson = "{\"id\":\"evt_1\",\"secretToken\":\"topsecret123\",\"amount\":500}",
            Status = WebhookDeliveryStatus.Succeeded,
            AttemptCount = 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.WebhookDeliveries.Add(delivery);

        var attempt = new WebhookDeliveryAttempt
        {
            WebhookDeliveryId = delivery.Id,
            AttemptNumber = 1,
            IsSuccess = true,
            ResponseStatusCode = 200,
            ResponseBodySummary = "{\"status\":\"ok\"}",
            DurationMs = 75,
            AttemptedAtUtc = DateTime.UtcNow
        };
        db.WebhookDeliveryAttempts.Add(attempt);
        await db.SaveChangesAsync();

        var deliveries = await service.GetMerchantDeliveriesAsync(userId);

        Assert.NotEmpty(deliveries);
        var item = deliveries.First(d => d.Id == delivery.Id);
        Assert.Equal("payment.succeeded", item.EventType);
        Assert.Equal("Succeeded", item.Status);
        Assert.Equal(200, item.LastStatusCode);
        Assert.Equal(75, item.LastDurationMs);
        Assert.DoesNotContain("topsecret123", item.PayloadMasked!);
        Assert.Contains("••••", item.PayloadMasked!);
    }
}

