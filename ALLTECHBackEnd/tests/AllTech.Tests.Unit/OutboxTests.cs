using System.Collections.Generic;
using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Security;
using Xunit;

namespace AllTech.Tests.Unit;

public class OutboxTests
{
    [Fact]
    public void OutboxMessage_Should_Initialize_With_Pending_Status()
    {
        // Arrange & Act
        var message = new OutboxMessage
        {
            EventId = "evt_test123",
            EventType = "payment.succeeded",
            MerchantId = Guid.NewGuid(),
            TargetUrl = "https://example.com/webhook",
            PayloadJson = "{}"
        };

        // Assert
        Assert.Equal("pending", message.Status);
        Assert.Equal(0, message.Attempts);
        Assert.True(message.NextAttemptAtUtc <= DateTime.UtcNow);
        Assert.Null(message.ProcessedAtUtc);
    }

    [Fact]
    public void WebhookPayload_Should_Sign_And_Verify_Correctly()
    {
        // Arrange
        var isSandbox = true;
        var secret = WebhookSecurity.GenerateSigningSecret(isSandbox);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var payload = new
        {
            id = "evt_payment_succeeded_001",
            type = "payment.succeeded",
            createdAt = DateTime.UtcNow.ToString("O"),
            livemode = !isSandbox,
            data = new
            {
                id = Guid.NewGuid(),
                amount = 50000,
                currency = "ETB",
                status = "succeeded"
            }
        };

        var rawJson = JsonSerializer.Serialize(payload);

        // Act
        var signature = WebhookSecurity.ComputeSignature(rawJson, secret, now);
        var header = WebhookSecurity.FormatSignatureHeader(now, signature);
        var isValid = WebhookSecurity.VerifySignature(rawJson, header, secret);

        // Assert
        Assert.NotEmpty(signature);
        Assert.Contains($"t={now}", header);
        Assert.Contains($"v1={signature}", header);
        Assert.True(isValid);
    }

    [Fact]
    public void WebhookPayload_Tampering_Should_Invalidate_Signature()
    {
        // Arrange
        var secret = WebhookSecurity.GenerateSigningSecret(isSandbox: false);
        var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var rawJson = "{\"id\":\"evt_100\",\"amount\":50000}";
        var signature = WebhookSecurity.ComputeSignature(rawJson, secret, now);
        var header = WebhookSecurity.FormatSignatureHeader(now, signature);

        // Act
        var tamperedJson = "{\"id\":\"evt_100\",\"amount\":99999}";
        var isValid = WebhookSecurity.VerifySignature(tamperedJson, header, secret);

        // Assert
        Assert.False(isValid);
    }

    [Fact]
    public void WebhookPayload_Expired_Timestamp_Should_Fail_Verification()
    {
        // Arrange
        var secret = WebhookSecurity.GenerateSigningSecret(isSandbox: true);
        var expiredTime = DateTimeOffset.UtcNow.AddMinutes(-10).ToUnixTimeSeconds();
        var rawJson = "{\"id\":\"evt_101\",\"amount\":1000}";
        var signature = WebhookSecurity.ComputeSignature(rawJson, secret, expiredTime);
        var header = WebhookSecurity.FormatSignatureHeader(expiredTime, signature);

        // Act
        var isValid = WebhookSecurity.VerifySignature(rawJson, header, secret, TimeSpan.FromMinutes(5));

        // Assert
        Assert.False(isValid);
    }
}

public class IntentSandboxModeTests
{
    [Fact]
    public void Mark_Then_IsSandbox_Round_Trips()
    {
        var metadata = new Dictionary<string, string> { ["CustomerName"] = "A" };
        AllTech.Payments.Implementation.Services.IntentSandboxMode.Mark(metadata);
        var json = System.Text.Json.JsonSerializer.Serialize(metadata);

        Assert.True(AllTech.Payments.Implementation.Services.IntentSandboxMode.IsSandbox(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("{\"Sandbox\":\"false\"}")]
    [InlineData("{\"CustomerName\":\"A\"}")]
    [InlineData("not json")]
    public void IsSandbox_False_For_Live_Or_Unreadable_Metadata(string? metadata)
    {
        Assert.False(AllTech.Payments.Implementation.Services.IntentSandboxMode.IsSandbox(metadata));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("whsec_live_abc", true)]
    public void Messages_Are_Only_Sent_With_Their_Own_Secret(string? secret, bool sendable)
    {
        // No shared default (whsec_live_default / whsec_test_default) is ever used to sign.
        var message = new AllTech.Payments.Infrastructure.Models.OutboxMessage { SigningSecret = secret };
        Assert.Equal(sendable, AllTech.Payments.Implementation.BackgroundServices.PaymentOutboxProcessor.HasSigningSecret(message));
    }
}
