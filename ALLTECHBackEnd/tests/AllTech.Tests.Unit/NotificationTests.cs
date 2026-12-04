using System;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using Xunit;

namespace AllTech.Tests.Unit;

public class NotificationTests
{
    [Theory]
    [InlineData("0911223344", "+251911223344")]
    [InlineData("0711223344", "+251711223344")]
    [InlineData("911223344", "+251911223344")]
    [InlineData("711223344", "+251711223344")]
    [InlineData("+251911223344", "+251911223344")]
    [InlineData("251911223344", "+251911223344")]
    [InlineData("+251 911 223 344", "+251911223344")]
    public void NormalizeEthiopianPhone_ValidNumbers_Should_FormatToE164(string input, string expected)
    {
        // Act
        var result = SmsSender.NormalizeEthiopianPhone(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("0811223344")]
    [InlineData("12345")]
    [InlineData("abcdef")]
    [InlineData("")]
    [InlineData(null)]
    public void NormalizeEthiopianPhone_InvalidNumbers_Should_ReturnNull(string? input)
    {
        // Act
        var result = SmsSender.NormalizeEthiopianPhone(input!);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task SmsSender_WithoutApiKey_Should_FallbackToSimulatedLog_And_ReturnSuccess()
    {
        // Arrange
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var httpClient = new HttpClient();
        var sender = new SmsSender(httpClient, configuration, NullLogger<SmsSender>.Instance);

        var request = new SmsMessageRequest("0911223344", "Your payment of 500.00 ETB succeeded.");

        // Act
        var result = await sender.SendSmsAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.StartsWith("sim_", result.MessageId);
        Assert.Null(result.Error);
    }

    [Fact]
    public void GenerateReceiptHtml_Should_Include_All_Required_Receipt_Fields()
    {
        // Arrange
        var request = new EmailReceiptRequest(
            ToEmail: "customer@example.et",
            CustomerName: "Abebe Kebede",
            MerchantName: "Addis Supermarket",
            OrderReference: "ORD-987654",
            AmountMinorUnits: 150_000L, // 1,500.00 ETB
            Currency: "ETB",
            PaymentMethod: "Telebirr USSD",
            PaidAtUtc: new DateTime(2026, 10, 18, 14, 30, 0, DateTimeKind.Utc));

        // Act
        var html = EmailReceiptSender.GenerateReceiptHtml(request);

        // Assert
        Assert.Contains("1,500.00 ETB", html);
        Assert.Contains("Addis Supermarket", html);
        Assert.Contains("ORD-987654", html);
        Assert.Contains("Telebirr USSD", html);
        Assert.Contains("Paid Successfully", html);
        Assert.Contains("AllTech Payment Receipt", html);
    }

    [Fact]
    public async Task EmailReceiptSender_WithoutSmtp_Should_FallbackToSimulatedLog_And_ReturnSuccess()
    {
        // Arrange
        var inMemorySettings = new System.Collections.Generic.Dictionary<string, string?>();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(inMemorySettings).Build();
        var sender = new EmailReceiptSender(configuration, NullLogger<EmailReceiptSender>.Instance);

        var request = new EmailReceiptRequest(
            ToEmail: "customer@example.et",
            CustomerName: "Abebe Kebede",
            MerchantName: "Addis Supermarket",
            OrderReference: "ORD-987654",
            AmountMinorUnits: 150_000L,
            Currency: "ETB",
            PaymentMethod: "Telebirr",
            PaidAtUtc: DateTime.UtcNow);

        // Act
        var result = await sender.SendReceiptAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.StartsWith("sim_email_", result.MessageId);
        Assert.Null(result.Error);
    }
}
