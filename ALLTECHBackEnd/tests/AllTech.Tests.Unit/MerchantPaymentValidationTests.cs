using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using Xunit;

namespace AllTech.Tests.Unit;

public class MerchantPaymentValidationTests
{
    private class FakeMerchantApiClient : IMerchantApiClient
    {
        public Dictionary<Guid, MerchantProfileDto> Merchants { get; } = new();

        public Task<MerchantProfileDto?> GetMerchantAsync(Guid merchantId, CancellationToken cancellationToken = default)
        {
            Merchants.TryGetValue(merchantId, out var merchant);
            return Task.FromResult(merchant);
        }

        public Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(Guid merchantId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RegisteredWebhookEndpointDto>?>([]);

        public Task<bool> ReportWebhookDeliveryAsync(WebhookDeliveryReportDto report, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
            => Task.FromResult(ApiKeyVerificationResult.Invalid);
    }

    private class FakeRiskService : IRiskService
    {
        public Task<RiskEvaluationResultDto> EvaluatePaymentRiskAsync(RiskEvaluationRequestDto request, CancellationToken cancellationToken = default)
            => Task.FromResult(new RiskEvaluationResultDto(true, 0, "allow", null, []));

        public Task RecordVelocityAsync(Guid merchantId, string? clientIp, string? phone, long amount, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<IReadOnlyList<RiskRuleDto>> GetRiskRulesAsync(Guid? merchantId = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RiskRuleDto>>([]);

        public Task<RiskRuleDto> CreateRiskRuleAsync(CreateRiskRuleRequestDto request, CancellationToken cancellationToken = default)
            => Task.FromResult(new RiskRuleDto(Guid.NewGuid(), request.Name, request.Description, request.RuleType, "active", request.Priority, request.Action, "{}", request.MerchantId, DateTime.UtcNow));

        public Task<IReadOnlyList<VelocityCounterDto>> GetVelocityCountersAsync(Guid merchantId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<VelocityCounterDto>>([]);
    }

    private class FakeProviderAdapter : IProviderAdapter
    {
        public string ProviderCode => "TELEBIRR";
        public ProviderType ProviderType => ProviderType.MobileMoney;

        public Task<CreatePaymentResultDto> CreatePaymentAsync(CreatePaymentRequestDto request, CancellationToken cancellationToken = default)
            => Task.FromResult(new CreatePaymentResultDto { Success = true, ProviderReference = "REF-123" });

        public Task<ProviderPaymentStatusDto> QueryPaymentAsync(string providerReference, CancellationToken cancellationToken = default)
            => Task.FromResult(new ProviderPaymentStatusDto { IsPaid = true, ProviderReference = providerReference });

        public Task<ProviderEventDto> ParseWebhookAsync(string rawBody, Microsoft.AspNetCore.Http.IHeaderDictionary headers, CancellationToken cancellationToken = default)
            => Task.FromResult(new ProviderEventDto { TradeStatus = "SUCCESS", ProviderReference = "REF-123" });
    }

    private static PaymentDbContext CreateInMemoryDb()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static PaymentIntentService CreateService(PaymentDbContext db, IMerchantApiClient merchantClient)
    {
        return new PaymentIntentService(
            db,
            [new FakeProviderAdapter()],
            null!,
            null!,
            null!,
            new FakeRiskService(),
            null!,
            new ReturnSignatureService(),
            new TestEnvironmentContext(),
            NullLogger<PaymentIntentService>.Instance,
            merchantClient);
    }

    [Fact]
    public async Task CreateIntent_Should_Throw_When_MerchantId_Is_Empty()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantClient = new FakeMerchantApiClient();
        var service = CreateService(db, merchantClient);

        var request = new CreatePaymentIntentRequestDto
        {
            MerchantId = Guid.Empty,
            Amount = 1000,
            IdempotencyKey = "key-1"
        };

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateIntentAsync(request));
        Assert.Equal(StatusCodes.Status400BadRequest, ex.StatusCode);
        Assert.Equal("merchant.required", ex.Code);
    }

    [Fact]
    public async Task CreateIntent_Should_Throw_404_When_Merchant_Not_Found()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantClient = new FakeMerchantApiClient();
        var service = CreateService(db, merchantClient);

        var nonExistentMerchantId = Guid.NewGuid();
        var request = new CreatePaymentIntentRequestDto
        {
            MerchantId = nonExistentMerchantId,
            Amount = 1000,
            IdempotencyKey = "key-2"
        };

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateIntentAsync(request));
        Assert.Equal(StatusCodes.Status404NotFound, ex.StatusCode);
        Assert.Equal("merchant.not_found", ex.Code);
    }

    [Fact]
    public async Task CreateIntent_Should_Throw_400_When_Merchant_Is_Suspended()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantId = Guid.NewGuid();
        var merchantClient = new FakeMerchantApiClient();
        merchantClient.Merchants[merchantId] = new MerchantProfileDto
        {
            Id = merchantId,
            LegalName = "Suspended Store PLC",
            TradeName = "Suspended Mart",
            Status = "Suspended"
        };

        var service = CreateService(db, merchantClient);

        var request = new CreatePaymentIntentRequestDto
        {
            MerchantId = merchantId,
            Amount = 2500,
            IdempotencyKey = "key-3"
        };

        // Act & Assert
        var ex = await Assert.ThrowsAsync<DomainException>(() => service.CreateIntentAsync(request));
        Assert.Equal(StatusCodes.Status400BadRequest, ex.StatusCode);
        Assert.Equal("merchant.inactive", ex.Code);
    }

    [Fact]
    public async Task CreateIntent_Should_Succeed_And_Enrich_Real_Merchant_Name_When_Active()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantId = Guid.NewGuid();
        var merchantClient = new FakeMerchantApiClient();
        merchantClient.Merchants[merchantId] = new MerchantProfileDto
        {
            Id = merchantId,
            LegalName = "Acme Retail Ethiopia PLC",
            TradeName = "Acme Electronics",
            Status = "Active",
            SupportEmail = "support@acme.et",
            SupportPhone = "+251911887766"
        };

        var service = CreateService(db, merchantClient);

        var request = new CreatePaymentIntentRequestDto
        {
            MerchantId = merchantId,
            Amount = 50000,
            Currency = "ETB",
            IdempotencyKey = "key-4"
        };

        // Act
        var result = await service.CreateIntentAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Acme Electronics", result.MerchantName);
        Assert.Equal("Acme Electronics", result.Branding?.BusinessName);
        Assert.Equal("support@acme.et", result.Branding?.SupportEmail);
        Assert.Equal("+251911887766", result.Branding?.SupportPhone);
    }

    [Fact]
    public async Task GetIntentById_Should_Enrich_Merchant_Name_From_MerchantApi()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantId = Guid.NewGuid();
        var merchantClient = new FakeMerchantApiClient();
        merchantClient.Merchants[merchantId] = new MerchantProfileDto
        {
            Id = merchantId,
            LegalName = "Z-Tech PLC",
            TradeName = "Z-Tech Online",
            Status = "Active",
            SupportEmail = "help@ztech.et",
            SupportPhone = "+251911001122"
        };

        var service = CreateService(db, merchantClient);

        // Create intent without explicit name (simulates older/unnamed intent)
        var intentId = Guid.NewGuid();
        db.PaymentIntents.Add(new PaymentIntent
        {
            Id = intentId,
            MerchantId = merchantId,
            Amount = 10000,
            Currency = "ETB",
            Status = "created",
            Metadata = "{}"
        });
        await db.SaveChangesAsync();

        // Act
        var result = await service.GetIntentByIdAsync(intentId);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("Z-Tech Online", result.MerchantName);
        Assert.Equal("Z-Tech Online", result.Branding?.BusinessName);
        Assert.Equal("help@ztech.et", result.Branding?.SupportEmail);
    }

    [Fact]
    public async Task CreateIntent_And_ProcessPayment_Should_Capture_Payer_Name_Phone_And_Email()
    {
        // Arrange
        using var db = CreateInMemoryDb();
        var merchantId = Guid.NewGuid();
        var merchantClient = new FakeMerchantApiClient();
        merchantClient.Merchants[merchantId] = new MerchantProfileDto
        {
            Id = merchantId,
            LegalName = "Acme Store PLC",
            TradeName = "Acme Store",
            Status = "Active"
        };

        var service = CreateService(db, merchantClient);

        // 1. Create intent with initial CustomerName
        var intent = await service.CreateIntentAsync(new CreatePaymentIntentRequestDto
        {
            MerchantId = merchantId,
            Amount = 50000,
            IdempotencyKey = "key-payer-info-1",
            CustomerName = "Abebe Kebede",
            CustomerPhone = "+251911223344",
            CustomerEmail = "abebe@example.com"
        });

        Assert.Equal("Abebe Kebede", intent.CustomerName);
        Assert.Equal("+251911223344", intent.CustomerPhone);
        Assert.Equal("abebe@example.com", intent.CustomerEmail);

        // 2. Process payment with updated checkout payer name and email
        var processResult = await service.ProcessPaymentAsync(new ProcessPaymentRequestDto
        {
            IntentId = intent.Id,
            ProviderCode = "TELEBIRR",
            PayerName = "Abebe Kebede Updated",
            PayerPhone = "+251911223344",
            PayerEmail = "abebe.updated@example.com"
        });

        Assert.True(processResult.Success);

        // Verify updated metadata
        var reloadedIntent = await service.GetIntentByIdAsync(intent.Id);
        Assert.NotNull(reloadedIntent);
        Assert.Equal("Abebe Kebede Updated", reloadedIntent.CustomerName);
        Assert.Equal("abebe.updated@example.com", reloadedIntent.CustomerEmail);
    }
}
