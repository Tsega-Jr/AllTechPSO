using System.Net;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using AllTech.Payments.Implementation.BackgroundServices;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Tests.Integration;

/// <summary>
/// Runs only when AllTech_TEST_POSTGRES holds a connection string to a database these tests may
/// migrate and write to (never a shared or production database), e.g.
/// Host=localhost;Port=5432;Database=AllTech_it;Username=AllTech;Password=...
/// </summary>
public sealed class PostgresFactAttribute : FactAttribute
{
    public PostgresFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(PostgresDatabase.ConnectionString))
            Skip = "Set AllTech_TEST_POSTGRES to a disposable PostgreSQL database to run this test.";
    }
}

/// <summary>Migrates the Payment and Merchant schemas once (Payment first: Merchant has a foreign key into it).</summary>
public sealed class PostgresDatabase : IAsyncLifetime
{
    public static string? ConnectionString => Environment.GetEnvironmentVariable("AllTech_TEST_POSTGRES");

    public PaymentDbContext Payment() => new(new DbContextOptionsBuilder<PaymentDbContext>()
        .UseNpgsql(ConnectionString, o => o.MigrationsHistoryTable("__AllTechMigrations", "payment"))
        .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
        .Options);

    public MerchantDbContext Merchant() => new(new DbContextOptionsBuilder<MerchantDbContext>()
        .UseNpgsql(ConnectionString, o => o.MigrationsHistoryTable("__AllTechMigrations", "merchant"))
        .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
        .Options);

    public async Task InitializeAsync()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return;
        await using (var payment = Payment()) await payment.Database.MigrateAsync();
        await using (var merchant = Merchant()) await merchant.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;
}

public class PostgresTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private sealed class LiveEnvironment : IEnvironmentContext
    {
        public AppEnvironment Current => AppEnvironment.Production;
        public bool IsSandbox => false;
    }

    private RefundService Refunds(PaymentDbContext db)
        => new(db, new LedgerService(db, new FeeCalculatorService(db), NullLogger<LedgerService>.Instance),
            new OutboxService(db, new LiveEnvironment(), NullLogger<OutboxService>.Instance),
            new TransactionEventService(db, NullLogger<TransactionEventService>.Instance), NullLogger<RefundService>.Instance);

    private async Task<PaymentIntent> PaidIntentAsync(long amount = 10_000)
    {
        await using var db = database.Payment();
        var intent = new PaymentIntent
        {
            MerchantId = Guid.NewGuid(),
            Amount = amount,
            Currency = "ETB",
            Status = "succeeded",
            MerchantOrderId = $"IT-{Guid.NewGuid():N}"[..20]
        };
        db.PaymentIntents.Add(intent);
        await db.SaveChangesAsync();
        return intent;
    }

    [PostgresFact]
    public async Task ConcurrentRefundsCannotRefundMoreThanWasPaid()
    {
        var intent = await PaidIntentAsync();

        // Two refunds of 6,000 on a 10,000 payment race on separate connections: the row lock makes
        // the second wait, see the first, and fail the balance check.
        async Task<Exception?> RefundAsync()
        {
            await using var db = database.Payment();
            try
            {
                await Refunds(db).CreateRefundAsync(new CreateRefundRequestDto { PaymentIntentId = intent.Id, Amount = 6_000, Reason = "race" });
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(RefundAsync)));

        Assert.Single(results, r => r is null);
        Assert.All(results.Where(r => r is not null), r => Assert.Equal("refund.exceeds_balance", Assert.IsType<DomainException>(r).Code));

        await using var check = database.Payment();
        var refunded = await check.Transactions.Where(t => t.PaymentIntentId == intent.Id && t.Type == "refund").SumAsync(t => t.Amount);
        Assert.Equal(6_000, refunded);
        Assert.Equal("partially_refunded", (await check.PaymentIntents.SingleAsync(i => i.Id == intent.Id)).Status);
        Assert.Single(await check.OutboxMessages.Where(m => m.PaymentIntentId == intent.Id && m.EventType == "refund.completed").ToListAsync());
    }

    [PostgresFact]
    public async Task UnpaidPaymentExpiresOnceWithTheConditionalUpdate()
    {
        await using var db = database.Payment();
        var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = 1_000, Status = "pending", ExpiresAt = DateTime.UtcNow.AddMinutes(-30) };
        var paid = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = 1_000, Status = "succeeded", ExpiresAt = DateTime.UtcNow.AddMinutes(-30) };
        db.PaymentIntents.AddRange(intent, paid);
        await db.SaveChangesAsync();

        var service = new PaymentIntentService(db, [], null!, null!, null!, null!, null!, new ReturnSignatureService(), new SandboxContext(), NullLogger<PaymentIntentService>.Instance);

        Assert.True(await service.ExpireIfUnpaidAsync(intent.Id));
        Assert.False(await service.ExpireIfUnpaidAsync(intent.Id)); // already expired: no second transition
        Assert.False(await service.ExpireIfUnpaidAsync(paid.Id));   // a paid payment never expires

        await using var check = database.Payment();
        Assert.Equal("expired", (await check.PaymentIntents.SingleAsync(i => i.Id == intent.Id)).Status);
        Assert.Equal("succeeded", (await check.PaymentIntents.SingleAsync(i => i.Id == paid.Id)).Status);
    }

    private sealed class SandboxContext : AllTech.Shared.Http.IEnvironmentContext
    {
        public bool IsSandbox => true;
        public AllTech.Shared.Enums.AppEnvironment Current => AllTech.Shared.Enums.AppEnvironment.Development;
    }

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

    /// <summary>Stands in for the Merchant API by reading the merchant database directly.</summary>
    private sealed class MerchantModule(PostgresDatabase database, WebhookSecretCipher cipher) : IMerchantApiClient
    {
        public Task<MerchantProfileDto?> GetMerchantAsync(Guid merchantId, CancellationToken cancellationToken = default)
            => Task.FromResult<MerchantProfileDto?>(null);

        public async Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            await using var db = database.Merchant();
            var service = new WebhookService(db, new LiveEnvironment(), new Clients(new Recorder()), cipher);
            var endpoints = await service.GetEndpointsForDeliveryAsync(merchantId, cancellationToken);
            return endpoints.Select(e => new RegisteredWebhookEndpointDto(e.Id, e.Url, e.IsActive, e.IsSandbox, e.SigningSecret, e.Events)).ToList();
        }

        public Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
            => Task.FromResult(ApiKeyVerificationResult.Invalid);

        public async Task<bool> ReportWebhookDeliveryAsync(WebhookDeliveryReportDto r, CancellationToken cancellationToken = default)
        {
            await using var db = database.Merchant();
            var service = new WebhookService(db, new LiveEnvironment(), new Clients(new Recorder()), cipher);
            return await service.RecordDeliveryAttemptAsync(new AllTech.Merchants.Implementation.Developer.DTOs.InternalWebhookDeliveryReport(
                r.DeliveryId, r.MerchantId, r.EndpointId, r.EventId, r.EventType, r.PayloadJson, r.AttemptNumber, r.IsSuccess,
                r.WillRetry, r.ResponseStatusCode, r.ResponseSummary, r.DurationMs, r.AttemptedAtUtc, r.NextRetryAtUtc), cancellationToken);
        }
    }

    [PostgresFact]
    public async Task PaymentEventReachesTheRegisteredEndpointSignedWithItsSecret()
    {
        var cipher = new WebhookSecretCipher(RandomNumberGenerator.GetBytes(32));
        var intent = await PaidIntentAsync();

        // The merchant, as the portal would have stored them: live app, endpoint subscribed to payment.succeeded.
        await using (var merchants = database.Merchant())
        {
            var merchant = new Merchant { Id = intent.MerchantId, Name = $"IT Shop {intent.MerchantId:N}", Status = MerchantStatus.Active };
            merchants.Merchants.Add(merchant);
            merchants.Developers.Add(new Developer { Id = merchant.Id, Email = $"{merchant.Id:N}@it.test", FullName = "IT" });
            var app = new DeveloperApplication { DeveloperId = merchant.Id, Name = "Live", ApplicationType = "Web", Environment = AppEnvironment.Production };
            merchants.Applications.Add(app);
            var endpoint = new WebhookEndpoint { ApplicationId = app.Id, Url = "https://shop.example.com/AllTech", SecretHash = $"hash|{cipher.Encrypt("whsec_live_it_secret")}" };
            merchants.WebhookEndpoints.Add(endpoint);
            merchants.WebhookSubscriptions.Add(new WebhookSubscription { WebhookEndpointId = endpoint.Id, EventType = WebhookEventType.PaymentSucceeded });
            await merchants.SaveChangesAsync();
        }

        await using var db = database.Payment();
        var parent = await new OutboxService(db, new LiveEnvironment(), NullLogger<OutboxService>.Instance)
            .EnqueuePaymentEventAsync(intent, "payment.succeeded");

        var http = new Recorder();
        var processor = new PaymentOutboxProcessor(null!, new Clients(http), NullLogger<PaymentOutboxProcessor>.Instance);
        var merchantModule = new MerchantModule(database, cipher);

        // Two dispatcher passes: fan-out, then the delivery. Other tests' rows may be due too.
        for (var pass = 0; pass < 2; pass++)
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            var batch = await PaymentOutboxProcessor.FetchPendingBatchAsync(db, CancellationToken.None);
            foreach (var message in batch.Where(m => m.MerchantId == intent.MerchantId))
                await processor.DispatchSingleMessageAsync(db, merchantModule, message, CancellationToken.None);
            await tx.CommitAsync();
        }

        var (request, body) = Assert.Single(http.Sent);
        Assert.Equal("https://shop.example.com/AllTech", request.RequestUri!.ToString());
        Assert.Equal(parent.EventId, request.Headers.GetValues("X-Event-Id").Single());
        Assert.True(WebhookSecurity.VerifySignature(body, request.Headers.GetValues(WebhookSecurity.HeaderSignature).Single(), "whsec_live_it_secret"));

        await using var check = database.Payment();
        var rows = await check.OutboxMessages.Where(m => m.MerchantId == intent.MerchantId).ToListAsync();
        Assert.Equal("fanned_out", rows.Single(m => m.Id == parent.Id).Status);
        var delivery = rows.Single(m => m.WebhookEndpointId != null);
        Assert.Equal("delivered", delivery.Status);
        Assert.Null(delivery.SigningSecret);

        // The attempt is in the merchant portal's delivery history.
        await using var merchantDb = database.Merchant();
        var history = await merchantDb.WebhookDeliveries.SingleAsync(d => d.Id == delivery.Id);
        Assert.Equal(WebhookDeliveryStatus.Succeeded, history.Status);
        Assert.Equal(parent.EventId, history.CorrelationId);
        Assert.Single(await merchantDb.WebhookDeliveryAttempts.Where(a => a.WebhookDeliveryId == delivery.Id).ToListAsync());
    }

    private async Task<List<Guid>> PendingMessagesAsync(int count, Guid merchantId)
    {
        await using var db = database.Payment();
        var messages = Enumerable.Range(0, count).Select(i => new OutboxMessage
        {
            EventId = $"evt_claim_{Guid.NewGuid():N}",
            EventType = "test.claim",
            MerchantId = merchantId,
            TargetUrl = "https://example.invalid/hook",
            Status = "pending",
            NextAttemptAtUtc = DateTime.UtcNow.AddMinutes(-1)
        }).ToList();
        db.OutboxMessages.AddRange(messages);
        await db.SaveChangesAsync();
        return messages.Select(m => m.Id).ToList();
    }

    [PostgresFact]
    public async Task ConcurrentDispatchersNeverClaimTheSameMessage()
    {
        var merchantId = Guid.NewGuid();
        var ours = (await PendingMessagesAsync(30, merchantId)).ToHashSet();

        // Three Payment API instances poll at the same moment.
        async Task<List<Guid>> ClaimAsync()
        {
            await using var db = database.Payment();
            return (await PaymentOutboxProcessor.FetchPendingBatchAsync(db, CancellationToken.None)).Select(m => m.Id).ToList();
        }

        var batches = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(ClaimAsync)));
        var claimed = batches.SelectMany(b => b).Where(ours.Contains).ToList();

        Assert.Equal(claimed.Count, claimed.Distinct().Count()); // nobody got a message someone else has
        Assert.Equal(ours.Count, claimed.Count);                  // and together they took all of them

        await using var check = database.Payment();
        Assert.All(await check.OutboxMessages.Where(m => m.MerchantId == merchantId).ToListAsync(), m => Assert.Equal("processing", m.Status));
    }

    [PostgresFact]
    public async Task AbandonedClaimIsPickedUpAgain()
    {
        var merchantId = Guid.NewGuid();
        var ids = await PendingMessagesAsync(2, merchantId);
        await using (var db = database.Payment())
        {
            // One was claimed by an instance that stopped mid-send; the other is being sent right now.
            var abandoned = await db.OutboxMessages.SingleAsync(m => m.Id == ids[0]);
            abandoned.Status = "processing";
            abandoned.UpdatedAtUtc = DateTime.UtcNow - PaymentOutboxProcessor.ClaimTimeout - TimeSpan.FromMinutes(1);
            var inFlight = await db.OutboxMessages.SingleAsync(m => m.Id == ids[1]);
            inFlight.Status = "processing";
            inFlight.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        var claimed = new List<Guid>();
        for (var round = 0; round < 5; round++) // other tests' rows may be due too
        {
            await using var db = database.Payment();
            var batch = await PaymentOutboxProcessor.FetchPendingBatchAsync(db, CancellationToken.None);
            claimed.AddRange(batch.Select(m => m.Id));
            if (batch.Count == 0) break;
        }

        Assert.Contains(ids[0], claimed);
        Assert.DoesNotContain(ids[1], claimed);
    }
}
