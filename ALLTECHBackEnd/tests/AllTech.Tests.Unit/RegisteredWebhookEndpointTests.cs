using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.BackgroundServices;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

/// <summary>
/// Payment events reach the webhook endpoints merchants register on the portal, signed with the
/// secret each endpoint's owner was shown, so the merchant can verify them.
/// </summary>
public class RegisteredWebhookEndpointTests
{
    private const string LiveSecret = "whsec_live_merchant_holds_this";
    private const string TestSecret = "whsec_test_merchant_holds_this";

    private sealed class LiveEnvironment : IEnvironmentContext
    {
        public AppEnvironment Current => AppEnvironment.Production;
        public bool IsSandbox => false;
    }

    private sealed class FakeMerchants : IMerchantApiClient
    {
        public List<RegisteredWebhookEndpointDto>? Endpoints { get; set; } = [];

        public Task<MerchantProfileDto?> GetMerchantAsync(Guid merchantId, CancellationToken cancellationToken = default)
            => Task.FromResult<MerchantProfileDto?>(null);

        public Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(Guid merchantId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RegisteredWebhookEndpointDto>?>(Endpoints);

        public Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
            => Task.FromResult(ApiKeyVerificationResult.Invalid);

        public List<WebhookDeliveryReportDto> Reports { get; } = [];

        public Task<bool> ReportWebhookDeliveryAsync(WebhookDeliveryReportDto report, CancellationToken cancellationToken = default)
        {
            Reports.Add(report);
            return Task.FromResult(true);
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<(HttpRequestMessage Request, string Body)> Sent { get; } = [];
        public HttpStatusCode Reply { get; set; } = HttpStatusCode.OK;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add((request, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(Reply);
        }
    }

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed record Harness(
        PaymentDbContext Db,
        OutboxService Outbox,
        PaymentOutboxProcessor Processor,
        FakeMerchants Merchants,
        RecordingHandler Http)
    {
        /// <summary>Runs the dispatcher until nothing is pending (fan-out, then the deliveries).</summary>
        public async Task DrainAsync()
        {
            for (var round = 0; round < 5; round++)
            {
                var pending = await Db.OutboxMessages.Where(m => m.Status == "pending").ToListAsync();
                if (pending.Count == 0) return;
                foreach (var message in pending)
                {
                    await Processor.DispatchSingleMessageAsync(Db, Merchants, message, CancellationToken.None);
                }
            }
        }
    }

    private static Harness Create()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var http = new RecordingHandler();
        var processor = new PaymentOutboxProcessor(null!, new Clients(http), NullLogger<PaymentOutboxProcessor>.Instance);
        return new Harness(db, new OutboxService(db, new LiveEnvironment(), NullLogger<OutboxService>.Instance), processor, new FakeMerchants(), http);
    }

    private static PaymentIntent Intent(bool sandbox = false) => new()
    {
        MerchantId = Guid.NewGuid(),
        Amount = 10_000,
        Currency = "ETB",
        Status = "succeeded",
        Metadata = sandbox ? """{"Sandbox":"true"}""" : "{}"
    };

    private static RegisteredWebhookEndpointDto Endpoint(
        string url = "https://shop.example.com/AllTech",
        bool sandbox = false,
        bool active = true,
        string? secret = null,
        params string[] events)
        => new(Guid.NewGuid(), url, active, sandbox, secret ?? (sandbox ? TestSecret : LiveSecret), events);

    [Fact]
    public async Task EventWithoutItsOwnUrlWaitsForTheRegisteredEndpoints()
    {
        var h = Create();

        var message = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");

        Assert.Equal("pending", message.Status);
        Assert.Null(message.SigningSecret); // no made-up secret the merchant never sees
        Assert.True(OutboxService.IsForRegisteredEndpoints(message));
    }

    [Fact]
    public async Task EventIsSignedWithTheSecretTheMerchantHolds()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint()];

        await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        var (request, body) = Assert.Single(h.Http.Sent);
        Assert.Equal("https://shop.example.com/AllTech", request.RequestUri!.ToString());
        var header = request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single();
        Assert.True(WebhookSecurity.VerifySignature(body, header, LiveSecret));
        Assert.Equal("payment.succeeded", request.Headers.GetValues("X-Event-Type").Single());
    }

    [Fact]
    public async Task EveryMatchingEndpointGetsTheEventUnderTheSameEventId()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint("https://a.example.com/hook", secret: "whsec_live_a"), Endpoint("https://b.example.com/hook", secret: "whsec_live_b")];

        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        Assert.Equal(2, h.Http.Sent.Count);
        Assert.All(h.Http.Sent, s => Assert.Equal(parent.EventId, s.Request.Headers.GetValues("X-Event-Id").Single()));
        var a = h.Http.Sent.Single(s => s.Request.RequestUri!.Host == "a.example.com");
        var b = h.Http.Sent.Single(s => s.Request.RequestUri!.Host == "b.example.com");
        Assert.True(WebhookSecurity.VerifySignature(a.Body, a.Request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_a"));
        Assert.True(WebhookSecurity.VerifySignature(b.Body, b.Request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_b"));

        var stored = await h.Db.OutboxMessages.AsNoTracking().ToListAsync();
        Assert.Equal("fanned_out", stored.Single(m => m.Id == parent.Id).Status);
        Assert.All(stored.Where(m => m.WebhookEndpointId != null), m =>
        {
            Assert.Equal("delivered", m.Status);
            Assert.Null(m.SigningSecret); // merchant secrets are never copied into the payment database
        });
    }

    [Fact]
    public async Task TestEventsNeverReachLiveEndpointsAndViceVersa()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint("https://live.example.com/hook"), Endpoint("https://test.example.com/hook", sandbox: true)];

        await h.Outbox.EnqueuePaymentEventAsync(Intent(sandbox: true), "payment.succeeded");
        await h.DrainAsync();

        var (request, body) = Assert.Single(h.Http.Sent);
        Assert.Equal("test.example.com", request.RequestUri!.Host);
        Assert.True(WebhookSecurity.VerifySignature(body, request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), TestSecret));
    }

    [Fact]
    public async Task OnlySubscribedOrAllEventEndpointsReceiveAnEvent()
    {
        var h = Create();
        h.Merchants.Endpoints =
        [
            Endpoint("https://failures.example.com/hook", events: "PaymentFailed"),
            Endpoint("https://successes.example.com/hook", events: "PaymentSucceeded"),
            Endpoint("https://everything.example.com/hook")
        ];

        await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        Assert.Equal(
            ["everything.example.com", "successes.example.com"],
            h.Http.Sent.Select(s => s.Request.RequestUri!.Host).OrderBy(x => x).ToArray());
    }

    [Fact]
    public async Task PausedOrSecretlessEndpointsGetNothing()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint(active: false), Endpoint("https://revoked.example.com/hook") with { SigningSecret = null }];

        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        Assert.Empty(h.Http.Sent);
        var stored = await h.Db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == parent.Id);
        Assert.Equal("skipped", stored.Status);
        Assert.Contains("No active live webhook endpoint", stored.LastError);
    }

    [Fact]
    public async Task RotatedSecretIsUsedForDeliveriesStillWaiting()
    {
        var h = Create();
        var endpoint = Endpoint();
        h.Merchants.Endpoints = [endpoint];
        h.Http.Reply = HttpStatusCode.ServiceUnavailable;

        await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync(); // first attempt fails and is scheduled for a retry

        h.Merchants.Endpoints = [endpoint with { SigningSecret = "whsec_live_rotated" }];
        h.Http.Reply = HttpStatusCode.OK;
        var delivery = await h.Db.OutboxMessages.SingleAsync(m => m.WebhookEndpointId != null);
        delivery.NextAttemptAtUtc = DateTime.UtcNow;
        await h.Db.SaveChangesAsync();
        await h.DrainAsync();

        var (request, body) = h.Http.Sent.Last();
        Assert.True(WebhookSecurity.VerifySignature(body, request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_rotated"));
        Assert.Equal("delivered", (await h.Db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == delivery.Id)).Status);
    }

    [Fact]
    public async Task EndpointRemovedBeforeDeliveryIsNotSentTo()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint()];
        h.Http.Reply = HttpStatusCode.ServiceUnavailable;
        await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        h.Merchants.Endpoints = [];
        var delivery = await h.Db.OutboxMessages.SingleAsync(m => m.WebhookEndpointId != null);
        delivery.NextAttemptAtUtc = DateTime.UtcNow;
        await h.Db.SaveChangesAsync();
        var sentBefore = h.Http.Sent.Count;
        await h.DrainAsync();

        Assert.Equal(sentBefore, h.Http.Sent.Count);
        var stored = await h.Db.OutboxMessages.AsNoTracking().SingleAsync(m => m.Id == delivery.Id);
        Assert.Equal("skipped", stored.Status);
        Assert.Contains("removed", stored.LastError);
    }

    [Fact]
    public async Task MerchantServiceDownMeansRetryLaterNotDrop()
    {
        var h = Create();
        h.Merchants.Endpoints = null; // lookup failed

        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.Processor.DispatchSingleMessageAsync(h.Db, h.Merchants, parent, CancellationToken.None);

        Assert.Equal("pending", parent.Status);
        Assert.True(parent.NextAttemptAtUtc > DateTime.UtcNow);
        Assert.Contains("Merchant service", parent.LastError);
    }

    [Fact]
    public async Task RetryingASkippedEventReachesAnEndpointAddedSince()
    {
        var h = Create();
        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();
        Assert.Equal("skipped", (await h.Db.OutboxMessages.AsNoTracking().SingleAsync()).Status);

        h.Merchants.Endpoints = [Endpoint()];
        await h.Outbox.RetryMessageAsync(parent.Id);
        await h.DrainAsync();

        Assert.Single(h.Http.Sent);
    }

    [Fact]
    public async Task RetryingAFannedOutEventDoesNotSendTwice()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint()];
        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.DrainAsync();

        await h.Outbox.RetryMessageAsync(parent.Id);
        await h.DrainAsync();

        Assert.Single(h.Http.Sent);
    }

    [Fact]
    public async Task PerRequestWebhookUrlStillWins()
    {
        var h = Create();
        h.Merchants.Endpoints = [Endpoint()];
        var intent = Intent();
        intent.Metadata = """{"WebhookUrl":"https://per-request.example.com/hook","WebhookSecret":"whsec_live_request"}""";

        await h.Outbox.EnqueuePaymentEventAsync(intent, "payment.succeeded");
        await h.DrainAsync();

        var (request, body) = Assert.Single(h.Http.Sent);
        Assert.Equal("per-request.example.com", request.RequestUri!.Host);
        Assert.True(WebhookSecurity.VerifySignature(body, request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_request"));
    }

    [Fact]
    public async Task EachAttemptIsReportedToTheMerchantsDeliveryHistory()
    {
        var h = Create();
        var endpoint = Endpoint();
        h.Merchants.Endpoints = [endpoint];
        h.Http.Reply = HttpStatusCode.ServiceUnavailable;

        var parent = await h.Outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");
        await h.Processor.DispatchSingleMessageAsync(h.Db, h.Merchants, parent, CancellationToken.None); // fan-out
        var delivery = await h.Db.OutboxMessages.SingleAsync(m => m.WebhookEndpointId != null);
        await h.Processor.DispatchSingleMessageAsync(h.Db, h.Merchants, delivery, CancellationToken.None); // fails, will retry

        var failed = Assert.Single(h.Merchants.Reports);
        Assert.Equal(endpoint.Id, failed.EndpointId);
        Assert.Equal(parent.EventId, failed.EventId); // the id the merchant sees, not the delivery row's
        Assert.Equal(1, failed.AttemptNumber);
        Assert.False(failed.IsSuccess);
        Assert.True(failed.WillRetry);
        Assert.Equal(503, failed.ResponseStatusCode);
        Assert.NotNull(failed.NextRetryAtUtc);

        h.Http.Reply = HttpStatusCode.OK;
        await h.Processor.DispatchSingleMessageAsync(h.Db, h.Merchants, delivery, CancellationToken.None); // the retry

        Assert.Equal(2, h.Merchants.Reports.Count);
        var succeeded = h.Merchants.Reports.Last();
        Assert.Equal(delivery.Id, succeeded.DeliveryId);
        Assert.Equal(2, succeeded.AttemptNumber);
        Assert.True(succeeded.IsSuccess);
        Assert.False(succeeded.WillRetry);
    }

    [Theory]
    [InlineData("payment.succeeded", "PaymentSucceeded")]
    [InlineData("payment.failed", "PaymentFailed")]
    [InlineData("payment.expired", "PaymentExpired")]
    [InlineData("refund.completed", "RefundCompleted")]
    [InlineData("settlement.paid", "SettlementPaid")]
    public void PaymentEventsMapToPortalSubscriptions(string eventType, string subscription)
        => Assert.Contains(subscription, WebhookEndpointRouting.SubscriptionsFor(eventType));

    [Theory]
    [InlineData("fraud.anomaly_detected", false)]
    [InlineData("payment.succeeded", true)]
    [InlineData("settlement.paid", true)]
    public void OnlyMerchantMoneyEventsGoToMerchantEndpoints(string eventType, bool expected)
        => Assert.Equal(expected, WebhookEndpointRouting.IsMerchantEvent(eventType));
}
