using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

/// <summary>Events go only to a merchant's webhook URL; without one they are recorded, not sent.</summary>
public class OutboxTargetTests
{
    private sealed class LiveEnvironment : IEnvironmentContext
    {
        public AppEnvironment Current => AppEnvironment.Production;
        public bool IsSandbox => false;
    }

    private static (PaymentDbContext Db, OutboxService Outbox) Harness()
    {
        var db = new PaymentDbContext(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        return (db, new OutboxService(db, new LiveEnvironment(), NullLogger<OutboxService>.Instance));
    }

    private static PaymentIntent Intent(string metadata = "{}", string? returnUrl = null)
        => new() { MerchantId = Guid.NewGuid(), Amount = 10_000, Status = "succeeded", Metadata = metadata, ReturnUrl = returnUrl };

    [Fact]
    public async Task MerchantWebhookUrlIsTheTarget()
    {
        var (_, outbox) = Harness();

        var message = await outbox.EnqueuePaymentEventAsync(Intent("""{"WebhookUrl":"https://shop.example.com/AllTech"}"""), "payment.succeeded");

        Assert.Equal("https://shop.example.com/AllTech", message.TargetUrl);
        Assert.Equal("pending", message.Status);
    }

    [Fact]
    public async Task CustomerReturnPageIsNeverUsedAsAWebhook()
    {
        var (_, outbox) = Harness();

        var message = await outbox.EnqueuePaymentEventAsync(Intent(returnUrl: "https://shop.example.com/thank-you"), "payment.succeeded");

        // Goes to the merchant's registered endpoints instead, never the browser page.
        Assert.Equal(string.Empty, message.TargetUrl);
        Assert.True(OutboxService.IsForRegisteredEndpoints(message));
    }

    [Fact]
    public async Task WithoutAWebhookUrlTheEventWaitsForRegisteredEndpoints()
    {
        var (db, outbox) = Harness();

        var message = await outbox.EnqueuePaymentEventAsync(Intent(), "payment.succeeded");

        Assert.Equal("pending", message.Status);
        Assert.DoesNotContain("localhost", message.TargetUrl);
        Assert.Null(message.SigningSecret);
        Assert.Single(await db.OutboxMessages.ToListAsync()); // still part of the event history
    }

    [Fact]
    public async Task SkippedEventCannotBeRetriedIntoNowhere()
    {
        var (db, outbox) = Harness();
        var message = new OutboxMessage { EventId = "evt_alert", EventType = "fraud.anomaly_detected", MerchantId = Guid.NewGuid(), TargetUrl = string.Empty, Status = "skipped" };
        db.OutboxMessages.Add(message);
        await db.SaveChangesAsync();

        await outbox.RetryMessageAsync(message.Id);

        Assert.Equal("skipped", (await db.OutboxMessages.AsNoTracking().SingleAsync()).Status);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MessagesWithoutATargetAreSkipped(string? target)
    {
        var message = new OutboxMessage { TargetUrl = target!, Status = "pending" };

        OutboxService.MarkSkippedIfNoTarget(message);

        Assert.Equal("skipped", message.Status);
    }
}
