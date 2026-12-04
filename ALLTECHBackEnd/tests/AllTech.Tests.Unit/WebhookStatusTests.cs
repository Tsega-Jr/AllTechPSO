using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

/// <summary>
/// PAY-02-T05 / AT-002 — webhook trade-status handling. Regression coverage for
/// the bug where PENDING / UNKNOWN / missing statuses failed the payment.
/// </summary>
public class WebhookStatusTests
{
    private static PaymentIntent CreateIntent(string status = "created") => new()
    {
        MerchantId = Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Amount = 25000,
        Status = status
    };

    private static PaymentAttempt CreateAttempt(PaymentIntent intent) => new()
    {
        PaymentIntentId = intent.Id,
        PaymentIntent = intent,
        MerchantId = intent.MerchantId,
        Amount = intent.Amount,
        Status = "pending"
    };

    [Theory]
    [InlineData("COMPLETED")]
    [InlineData("completed")]
    [InlineData(" SUCCESS ")]
    [InlineData("Succeeded")]
    [InlineData("PAID")]
    public void Classify_Maps_Explicit_Success_Statuses(string status)
    {
        Assert.Equal(
            WebhookStatusRules.WebhookOutcome.Success,
            WebhookStatusRules.Classify(status));
    }

    [Theory]
    [InlineData("FAILED")]
    [InlineData("failure")]
    [InlineData("DECLINED")]
    [InlineData("REJECTED")]
    [InlineData("CANCELLED")]
    [InlineData("CANCELED")]
    [InlineData("EXPIRED")]
    [InlineData("TIMEOUT")]
    public void Classify_Maps_Explicit_Failure_Statuses(string status)
    {
        Assert.Equal(
            WebhookStatusRules.WebhookOutcome.Failure,
            WebhookStatusRules.Classify(status));
    }

    [Theory]
    [InlineData("PENDING")]
    [InlineData("PROCESSING")]
    [InlineData("UNKNOWN")]
    [InlineData("REQUIRES_ACTION")]
    [InlineData("SOME_NEW_PROVIDER_STATUS")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Classify_Treats_NonFinal_And_Unknown_As_Pending(string? status)
    {
        Assert.Equal(
            WebhookStatusRules.WebhookOutcome.Pending,
            WebhookStatusRules.Classify(status));
        Assert.False(WebhookStatusRules.IsFinalOutcome(status));
    }

    [Fact]
    public void ApplyOutcome_Success_Completes_Attempt_And_Intent()
    {
        var intent = CreateIntent();
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, "COMPLETED");

        Assert.Equal("succeeded", attempt.Status);
        Assert.NotNull(attempt.CompletedAt);
        Assert.Equal("succeeded", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Pending_Keeps_Payment_Open()
    {
        var intent = CreateIntent("created");
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, "PENDING");

        Assert.Equal("pending", attempt.Status);
        Assert.Null(attempt.CompletedAt);
        Assert.Equal("pending", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Missing_Status_Does_Not_Fail_Payment()
    {
        // Telebirr callbacks without tradeStatus used to default the payment to
        // COMPLETED; anything non-success then failed it. Both are wrong.
        var intent = CreateIntent("pending");
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, tradeStatus: null);

        Assert.Equal("pending", attempt.Status);
        Assert.Null(attempt.CompletedAt);
        Assert.Equal("pending", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Unknown_Status_Does_Not_Fail_Payment()
    {
        var intent = CreateIntent("pending");
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, "UNKNOWN");

        Assert.Equal("pending", attempt.Status);
        Assert.Equal("pending", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Late_Pending_Does_Not_Demote_Succeeded_Intent()
    {
        var intent = CreateIntent("succeeded");
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, "PENDING");

        Assert.Equal("succeeded", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Late_Pending_Does_Not_Demote_Succeeded_Attempt()
    {
        // Out-of-order webhooks: SUCCESS first, then a late PENDING. The
        // attempt must stay succeeded with its CompletedAt intact.
        var intent = CreateIntent("succeeded");
        var attempt = CreateAttempt(intent);
        attempt.Status = "succeeded";
        attempt.CompletedAt = DateTime.UtcNow;

        WebhookStatusRules.ApplyOutcome(attempt, intent, "PENDING");

        Assert.Equal("succeeded", attempt.Status);
        Assert.NotNull(attempt.CompletedAt);
        Assert.Equal("succeeded", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Late_Pending_Does_Not_Revive_Failed_Attempt()
    {
        var intent = CreateIntent("failed");
        var attempt = CreateAttempt(intent);
        attempt.Status = "failed";
        attempt.CompletedAt = DateTime.UtcNow;

        WebhookStatusRules.ApplyOutcome(attempt, intent, "PENDING");

        Assert.Equal("failed", attempt.Status);
        Assert.NotNull(attempt.CompletedAt);
        Assert.Equal("failed", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Failure_Marks_Attempt_And_Intent_Failed()
    {
        var intent = CreateIntent("pending");
        var attempt = CreateAttempt(intent);

        WebhookStatusRules.ApplyOutcome(attempt, intent, "FAILED");

        Assert.Equal("failed", attempt.Status);
        Assert.NotNull(attempt.CompletedAt);
        Assert.Equal("failed", intent.Status);
    }

    [Fact]
    public void ApplyOutcome_Works_Without_An_Intent()
    {
        var attempt = CreateAttempt(CreateIntent());

        WebhookStatusRules.ApplyOutcome(attempt, intent: null, "PENDING");

        Assert.Equal("pending", attempt.Status);
        Assert.Null(attempt.CompletedAt);
    }
}
