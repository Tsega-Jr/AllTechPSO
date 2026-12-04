using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Exceptions;

namespace AllTech.Tests.Unit;

public class IntentIdempotencyTests
{
    private static readonly Guid Merchant = Guid.NewGuid();

    private static (PaymentDbContext Db, PaymentIntentService Service) Harness()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var service = new PaymentIntentService(db, [], null!, null!, null!, null!, null!, new ReturnSignatureService(), new TestEnvironmentContext(), NullLogger<PaymentIntentService>.Instance);
        return (db, service);
    }

    private static CreatePaymentIntentRequestDto Request(string? key, long amount = 25_000, string? order = "ORD-1", Guid? merchant = null) => new()
    {
        MerchantId = merchant ?? Merchant,
        IdempotencyKey = key!,
        MerchantOrderId = order,
        Amount = amount,
        Currency = "ETB",
        Description = "Room 12"
    };

    [Fact]
    public async Task SameKeyAndSamePaymentReturnsTheOriginal()
    {
        var (db, service) = Harness();

        var first = await service.CreateIntentAsync(Request("key-1"));
        var retry = await service.CreateIntentAsync(Request("key-1"));

        Assert.Equal(first.Id, retry.Id);
        Assert.Equal(1, await db.PaymentIntents.CountAsync());
    }

    [Theory]
    [InlineData(99_999L, "ORD-1")]
    [InlineData(25_000L, "ORD-2")]
    [InlineData(25_000L, null)]
    public async Task SameKeyForADifferentPaymentIsAConflict(long amount, string? order)
    {
        var (db, service) = Harness();
        await service.CreateIntentAsync(Request("key-1"));

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateIntentAsync(Request("key-1", amount, order)));

        Assert.Equal(409, ex.StatusCode);
        Assert.Equal("intent.idempotency_conflict", ex.Code);
        Assert.Equal(1, await db.PaymentIntents.CountAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task RequestsWithoutAKeyAreSeparatePayments(string? key)
    {
        var (db, service) = Harness();

        var a = await service.CreateIntentAsync(Request(key, order: "ORD-A"));
        var b = await service.CreateIntentAsync(Request(key, amount: 50_000, order: "ORD-B"));

        Assert.NotEqual(a.Id, b.Id);
        Assert.Equal(50_000, (await db.PaymentIntents.AsNoTracking().SingleAsync(i => i.Id == b.Id)).Amount);
        Assert.All(await db.PaymentIntents.ToListAsync(), i => Assert.Null(i.IdempotencyKey));
    }

    [Fact]
    public async Task KeysAreScopedPerMerchant()
    {
        var (_, service) = Harness();

        var mine = await service.CreateIntentAsync(Request("key-1"));
        var theirs = await service.CreateIntentAsync(Request("key-1", amount: 1_000, merchant: Guid.NewGuid()));

        Assert.NotEqual(mine.Id, theirs.Id);
    }
}
