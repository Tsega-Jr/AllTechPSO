using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Tests.Unit;

/// <summary>
/// Unit tests for the append-only TransactionEvent timeline (PAY-01-T09):
/// hash determinism / tamper-evidence, append semantics, chronological ordering,
/// and unknown-intent 404 contract.
/// </summary>
public class TransactionEventTests
{
    private static PaymentDbContext NewDbContext()
        => new(new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static TransactionEventService NewService(PaymentDbContext db)
        => new(db, NullLogger<TransactionEventService>.Instance);

    private static async Task<PaymentIntent> SeedIntentAsync(PaymentDbContext db)
    {
        var intent = new PaymentIntent
        {
            MerchantId = Guid.NewGuid(),
            Amount = 500_00,
            Currency = "ETB",
            Status = "created"
        };
        db.PaymentIntents.Add(intent);
        await db.SaveChangesAsync();
        return intent;
    }

    // ── Hasher ───────────────────────────────────────────────────────────

    [Fact]
    public void ComputeHash_Is_Deterministic_And_64CharLowercaseHex()
    {
        var payload = TransactionEventService.BuildCanonicalPayload(
            new TransactionEventRequest(Guid.NewGuid(), "payment.created", null, "created"),
            occurredAtUtc: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        var h1 = TransactionEventHasher.Compute(payload);
        var h2 = TransactionEventHasher.Compute(payload);

        Assert.Equal(h1, h2);
        Assert.Equal(64, h1.Length);
        Assert.True(h1.All(c => char.IsAsciiHexDigit(c) && !char.IsAsciiLetterUpper(c)),
            "hash must be lowercase hex");
    }

    [Fact]
    public void ComputeHash_Detects_Tampering()
    {
        var payload = TransactionEventService.BuildCanonicalPayload(
            new TransactionEventRequest(Guid.NewGuid(), "payment.succeeded", "pending", "succeeded"),
            occurredAtUtc: DateTime.UtcNow);

        var tampered = payload.Replace("succeeded", "failed");

        Assert.NotEqual(TransactionEventHasher.Compute(payload), TransactionEventHasher.Compute(tampered));
    }

    [Fact]
    public void CanonicalPayload_Contains_Core_Fields_In_Fixed_Order()
    {
        var intentId = Guid.NewGuid();
        var at = new DateTime(2026, 6, 15, 10, 30, 0, DateTimeKind.Utc);

        var payload = TransactionEventService.BuildCanonicalPayload(
            new TransactionEventRequest(intentId, "payment.pending", "created", "pending",
                ProviderCode: "TELEBIRR", ProviderReference: "TB-REF-1",
                CorrelationId: "corr-42"),
            at);

        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;

        // Fixed member order → deterministic hash
        var names = root.EnumerateObject().Select(p => p.Name).ToArray();
        Assert.Equal(new[]
        {
            "eventType", "paymentIntentId", "fromStatus", "toStatus", "paymentAttemptId",
            "providerCode", "providerReference", "actorType", "actorId", "reason",
            "correlationId", "occurredAtUtc"
        }, names);

        Assert.Equal("payment.pending", root.GetProperty("eventType").GetString());
        Assert.Equal("TELEBIRR", root.GetProperty("providerCode").GetString());
        Assert.Equal("corr-42", root.GetProperty("correlationId").GetString());
        Assert.Equal(at.ToString("O"), root.GetProperty("occurredAtUtc").GetString());
    }

    // ── Append + timeline ────────────────────────────────────────────────

    [Fact]
    public async Task AppendAsync_Persists_Event_With_Hash_Matching_Payload()
    {
        var db = NewDbContext();
        var intent = await SeedIntentAsync(db);
        var service = NewService(db);

        var evt = await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.created", null, "created"), CancellationToken.None);

        var stored = await db.TransactionEvents.AsNoTracking().SingleAsync(e => e.Id == evt.Id);
        Assert.Equal("payment.created", stored.EventType);
        Assert.Null(stored.FromStatus);
        Assert.Equal("created", stored.ToStatus);
        Assert.Equal(TransactionEventHasher.Compute(stored.PayloadJson), stored.PayloadHash);
    }

    [Fact]
    public async Task GetTimelineAsync_Returns_Events_In_Chronological_Order()
    {
        var db = NewDbContext();
        var intent = await SeedIntentAsync(db);
        var service = NewService(db);

        // Insert deliberately out of chronological order.
        await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.succeeded", "pending", "succeeded",
            OccurredAtUtc: DateTime.UtcNow.AddMinutes(10)), CancellationToken.None);
        await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.created", null, "created",
            OccurredAtUtc: DateTime.UtcNow.AddMinutes(-5)), CancellationToken.None);
        await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.pending", "created", "pending",
            OccurredAtUtc: DateTime.UtcNow), CancellationToken.None);

        var timeline = await service.GetTimelineAsync(intent.Id, CancellationToken.None);

        Assert.NotNull(timeline);
        Assert.Equal(3, timeline!.Count);
        Assert.Equal(new[] { "payment.created", "payment.pending", "payment.succeeded" },
            timeline.Select(e => e.EventType).ToArray());
    }

    [Fact]
    public async Task GetTimelineAsync_Returns_Null_For_Unknown_Intent()
    {
        var db = NewDbContext();
        var service = NewService(db);

        var timeline = await service.GetTimelineAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.Null(timeline);
    }

    [Fact]
    public async Task Append_Does_Not_Mutate_Previous_Events()
    {
        var db = NewDbContext();
        var intent = await SeedIntentAsync(db);
        var service = NewService(db);

        var first = await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.created", null, "created"), CancellationToken.None);

        await service.AppendAsync(new TransactionEventRequest(
            intent.Id, "payment.pending", "created", "pending"), CancellationToken.None);

        var rows = await db.TransactionEvents.AsNoTracking().ToListAsync();
        Assert.Equal(2, rows.Count);

        var originalFirst = rows.Single(e => e.Id == first.Id);
        Assert.Equal("payment.created", originalFirst.EventType);
        Assert.Null(originalFirst.FromStatus);
        Assert.Equal(TransactionEventHasher.Compute(originalFirst.PayloadJson), originalFirst.PayloadHash);
    }

    // ── Model defaults ───────────────────────────────────────────────────

    [Fact]
    public void TransactionEvent_Should_Default_To_SystemActor_And_Now()
    {
        var before = DateTime.UtcNow;
        var evt = new TransactionEvent();

        Assert.Equal("system", evt.ActorType);
        Assert.True(evt.OccurredAtUtc >= before.AddSeconds(-1));
        Assert.Equal(string.Empty, evt.PayloadHash);
    }
}
