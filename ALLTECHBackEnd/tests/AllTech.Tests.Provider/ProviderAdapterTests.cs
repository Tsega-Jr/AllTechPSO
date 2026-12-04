using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Infrastructure.Enums.Providers;
using Xunit;

namespace AllTech.Tests.Provider;

public class ProviderAdapterTests
{
    private readonly HttpClient _httpClient = new();

    [Fact]
    public async Task CbeBirrAdapter_Should_Return_Success_And_Reference_On_Valid_Request()
    {
        // Arrange
        var adapter = new CbeBirrAdapter(_httpClient, NullLogger<CbeBirrAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 100000,
            Currency = "ETB",
            PaymentReference = "TEST-REF-CBE-001",
            CustomerPhone = "+251911223344",
            ReturnUrl = "https://merchant.AllTech.et/return",
            MerchantName = "AllTech Test Merchant"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.NotEmpty(result.ProviderReference);
        Assert.NotEmpty(result.RedirectUrl);
        Assert.Equal("CBEBIRR", adapter.ProviderCode);
        Assert.Equal(ProviderType.MobileMoney, adapter.ProviderType);
    }

    [Fact]
    public async Task CbeBirrAdapter_Should_Fail_When_Amount_Is_Zero_Or_Negative()
    {
        // Arrange
        var adapter = new CbeBirrAdapter(_httpClient, NullLogger<CbeBirrAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 0,
            PaymentReference = "INVALID"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.False(result.Success);
        Assert.Equal("Payment amount must be greater than zero.", result.ErrorMessage);
    }

    [Fact]
    public async Task MpesaAdapter_Should_Return_Success_And_Reference_On_Valid_Request()
    {
        // Arrange
        var adapter = new MpesaAdapter(_httpClient, NullLogger<MpesaAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 50000,
            Currency = "ETB",
            PaymentReference = "TEST-REF-MPESA-001",
            CustomerPhone = "+251711223344",
            ReturnUrl = "https://merchant.AllTech.et/return",
            MerchantName = "AllTech Test Merchant"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.NotEmpty(result.ProviderReference);
        Assert.Equal("MPESA", adapter.ProviderCode);
        Assert.Equal(ProviderType.MobileMoney, adapter.ProviderType);
    }

    [Fact]
    public async Task AwashAdapter_Should_Return_Success_And_Reference_On_Valid_Request()
    {
        // Arrange
        var adapter = new AwashAdapter(_httpClient, NullLogger<AwashAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 25000,
            Currency = "ETB",
            PaymentReference = "TEST-REF-AWASH-001",
            ReturnUrl = "https://merchant.AllTech.et/return",
            MerchantName = "AllTech Test Merchant"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.NotEmpty(result.ProviderReference);
        Assert.Equal("AWASH", adapter.ProviderCode);
        Assert.Equal(ProviderType.Bank, adapter.ProviderType);
    }

    [Fact]
    public async Task CybersourceAdapter_Should_Return_Success_And_Signed_Redirect_On_Valid_Request()
    {
        // Arrange: only sandbox simulates card acceptance (live is not integrated yet).
        var adapter = new CybersourceAdapter(_httpClient, new Mode(isSandbox: true), NullLogger<CybersourceAdapter>.Instance);
        var request = new CreatePaymentRequestDto
        {
            AmountMinorUnits = 15000,
            Currency = "USD",
            PaymentReference = "TEST-REF-CARD-001",
            ReturnUrl = "https://merchant.AllTech.et/return",
            MerchantName = "AllTech Test Merchant"
        };

        // Act
        var result = await adapter.CreatePaymentAsync(request);

        // Assert
        Assert.True(result.Success);
        Assert.NotEmpty(result.ProviderReference);
        Assert.NotEmpty(result.RedirectUrl);
        Assert.Equal("CYBERSOURCE", adapter.ProviderCode);
        Assert.Equal(ProviderType.Card, adapter.ProviderType);
    }

    [Fact]
    public async Task CybersourceAdapter_Refuses_Live_Payments_Until_Live_Integration_Exists()
    {
        var adapter = new CybersourceAdapter(_httpClient, new Mode(isSandbox: false), NullLogger<CybersourceAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(new CreatePaymentRequestDto
        {
            AmountMinorUnits = 15000,
            Currency = "USD",
            PaymentReference = "TEST-REF-CARD-002",
            ReturnUrl = "https://merchant.AllTech.et/return",
            MerchantName = "AllTech Test Merchant"
        });

        Assert.False(result.Success); // fail closed: never report an unprocessed card payment as accepted
    }

    private sealed class Mode(bool isSandbox) : AllTech.Shared.Http.IEnvironmentContext
    {
        public AllTech.Shared.Enums.AppEnvironment Current => isSandbox ? AllTech.Shared.Enums.AppEnvironment.Development : AllTech.Shared.Enums.AppEnvironment.Production;
        public bool IsSandbox => isSandbox;
    }

    [Fact]
    public void CybersourceAdapter_Should_Sign_Fields_With_HMAC_SHA256()
    {
        // Arrange
        var fields = new Dictionary<string, string>
        {
            ["amount"] = "150.00",
            ["currency"] = "USD",
            ["reference_number"] = "REF-12345"
        };
        var secret = "test_secret_key_1234567890";

        // Act
        var signature = CybersourceAdapter.SignFields(fields, secret);

        // Assert
        Assert.NotEmpty(signature);
        Assert.Equal(signature, CybersourceAdapter.SignFields(fields, secret));
    }

    [Fact]
    public async Task CbeBirrAdapter_Should_Parse_Successful_Webhook_Payload()
    {
        // Arrange
        var adapter = new CbeBirrAdapter(_httpClient, NullLogger<CbeBirrAdapter>.Instance);
        var json = """
        {
            "status": "SUCCESS",
            "referenceId": "ORDER-CBE-999",
            "providerTxId": "CBE-TX-8888"
        }
        """;
        var headers = new HeaderDictionary();

        // Act
        var evt = await adapter.ParseWebhookAsync(json, headers);

        // Assert
        Assert.Equal("COMPLETED", evt.TradeStatus);
        Assert.Equal("ORDER-CBE-999", evt.OutOrderNo);
        Assert.Equal("CBE-TX-8888", evt.ProviderReference);
    }
}
