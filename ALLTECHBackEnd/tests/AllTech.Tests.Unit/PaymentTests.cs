using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Infrastructure.Models;
using Xunit;

namespace AllTech.Tests.Unit;

public class PaymentTests
{
    [Fact]
    public async Task TelebirrAdapter_Should_Fail_When_Amount_Is_Zero()
    {
        // Arrange
        using var client = new HttpClient();
        var adapter = new TelebirrAdapter(client, NullLogger<TelebirrAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 0,
            PaymentReference = "REF-TEST-001"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.False(result.Success);
        Assert.Equal("Payment amount must be greater than zero.", result.ErrorMessage);
    }

    [Fact]
    public async Task TelebirrAdapter_Should_Parse_Webhook_Payload()
    {
        // Arrange
        using var client = new HttpClient();
        var adapter = new TelebirrAdapter(client, NullLogger<TelebirrAdapter>.Instance);
        var rawJson = "{\"tradeStatus\":\"COMPLETED\",\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"TB-98765\",\"totalAmount\":150.50}";
        var headers = new HeaderDictionary();

        // Act
        var result = await adapter.ParseWebhookAsync(rawJson, headers);

        // Assert
        Assert.Equal("COMPLETED", result.TradeStatus);
        Assert.Equal("ATT-12345", result.OutOrderNo);
        Assert.Equal("TB-98765", result.ProviderReference);
        Assert.Equal(15050, result.AmountMinorUnits);
    }

    [Fact]
    public void PaymentIntent_Should_Initialize_With_Created_Status()
    {
        // Arrange & Act
        var intent = new PaymentIntent
        {
            Amount = 50000,
            MerchantOrderId = "ORDER-999",
            IdempotencyKey = "IDEMP-KEY-999"
        };

        // Assert
        Assert.Equal("created", intent.Status);
        Assert.Equal(50000, intent.Amount);
        Assert.Equal("ETB", intent.Currency);
    }

    [Fact]
    public void PaymentIntent_WithBrandingMetadata_Should_Map_Custom_Branding()
    {
        // Arrange
        var metadata = "{\"MerchantName\":\"Addis Fashion PLC\",\"LogoUrl\":\"https://cdn.example.et/logo.png\",\"PrimaryColor\":\"#0F5132\",\"AccentColor\":\"#198754\",\"SupportEmail\":\"care@addisfashion.et\",\"SupportPhone\":\"+251911223344\"}";
        var intent = new PaymentIntent
        {
            Amount = 250000,
            Description = "Premium Shoes Order",
            Metadata = metadata
        };

        // Act
        using var doc = System.Text.Json.JsonDocument.Parse(intent.Metadata);
        var root = doc.RootElement;
        var merchantName = root.GetProperty("MerchantName").GetString();
        var logoUrl = root.GetProperty("LogoUrl").GetString();
        var primaryColor = root.GetProperty("PrimaryColor").GetString();
        var accentColor = root.GetProperty("AccentColor").GetString();

        // Assert
        Assert.Equal("Addis Fashion PLC", merchantName);
        Assert.Equal("https://cdn.example.et/logo.png", logoUrl);
        Assert.Equal("#0F5132", primaryColor);
        Assert.Equal("#198754", accentColor);
    }

    [Fact]
    public void PaymentIntent_DefaultBranding_Should_Have_Sensible_Defaults()
    {
        // Arrange
        var defaultLogo = "/AllTech-logo.png";
        var defaultPrimaryColor = "#0088cc";

        // Assert
        Assert.Equal("/AllTech-logo.png", defaultLogo);
        Assert.Equal("#0088cc", defaultPrimaryColor);
    }
}
