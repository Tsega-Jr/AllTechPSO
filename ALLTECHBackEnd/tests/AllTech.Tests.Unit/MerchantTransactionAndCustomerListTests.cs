using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Tests.Unit;

public class MerchantTransactionAndCustomerListTests
{
    private static PaymentDbContext CreateDb()
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        return new PaymentDbContext(options);
    }

    private static PaymentIntentService CreateIntentService(PaymentDbContext db)
    {
        return new PaymentIntentService(
            db,
            [new ListTestProviderAdapter()],
            null!,
            null!,
            null!,
            new ListTestRiskService(),
            null!,
            new ReturnSignatureService(),
            new TestEnvironmentContext { IsSandbox = false },
            NullLogger<PaymentIntentService>.Instance);
    }

    private static async Task<(Guid MerchantA, Guid MerchantB, Customer Hanna, Customer Dawit)> SeedAsync(PaymentDbContext db)
    {
        var merchantA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var merchantB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        var hanna = new Customer
        {
            MerchantId = merchantA,
            Name = "Hanna Tadesse",
            Email = "hanna@example.com",
            Phone = "+251911234567"
        };
        var dawit = new Customer
        {
            MerchantId = merchantA,
            Name = "Dawit Alemu",
            Email = "dawit@example.com",
            Phone = "+251928884120"
        };
        var otherMerchantCustomer = new Customer
        {
            MerchantId = merchantB,
            Name = "Secret Other",
            Email = "other@merchant-b.et",
            Phone = "+251900000000"
        };

        db.Customers.AddRange(hanna, dawit, otherMerchantCustomer);

        var older = DateTime.UtcNow.AddDays(-2);
        var newer = DateTime.UtcNow.AddHours(-1);

        db.PaymentIntents.AddRange(
            new PaymentIntent
            {
                MerchantId = merchantA,
                CustomerId = hanna.Id,
                MerchantOrderId = "ORD-HANNA-1",
                Amount = 15000,
                Currency = "ETB",
                Status = "succeeded",
                PreferredProvider = "TELEBIRR",
                Description = "Coffee order",
                CreatedAtUtc = older,
                Metadata = """{"CustomerName":"Hanna Tadesse","CustomerEmail":"hanna@example.com","CustomerPhone":"+251911234567"}"""
            },
            new PaymentIntent
            {
                MerchantId = merchantA,
                CustomerId = hanna.Id,
                MerchantOrderId = "ORD-HANNA-2",
                Amount = 25000,
                Currency = "ETB",
                Status = "pending",
                PreferredProvider = "MPESA",
                Description = "Second order",
                CreatedAtUtc = newer,
                Metadata = """{"CustomerName":"Hanna Tadesse","CustomerEmail":"hanna@example.com"}"""
            },
            new PaymentIntent
            {
                MerchantId = merchantA,
                CustomerId = dawit.Id,
                MerchantOrderId = "ORD-DAWIT-1",
                Amount = 5000,
                Currency = "ETB",
                Status = "failed",
                PreferredProvider = "TELEBIRR",
                Description = "Failed checkout",
                CreatedAtUtc = DateTime.UtcNow.AddHours(-3)
            },
            new PaymentIntent
            {
                MerchantId = merchantB,
                CustomerId = otherMerchantCustomer.Id,
                MerchantOrderId = "ORD-OTHER",
                Amount = 99999,
                Currency = "ETB",
                Status = "succeeded",
                PreferredProvider = "TELEBIRR",
                Description = "Should never leak",
                CreatedAtUtc = DateTime.UtcNow
            });

        await db.SaveChangesAsync();

        var hannaPending = db.PaymentIntents.Single(i => i.MerchantOrderId == "ORD-HANNA-2");
        db.PaymentAttempts.Add(new PaymentAttempt
        {
            PaymentIntentId = hannaPending.Id,
            MerchantId = merchantA,
            ProviderCode = "MPESA",
            Status = "pending",
            Amount = 25000,
            Currency = "ETB",
            ProviderReference = "MPESA-REF-88",
            StartedAt = newer
        });

        var hannaPaid = db.PaymentIntents.Single(i => i.MerchantOrderId == "ORD-HANNA-1");
        db.PaymentAttempts.Add(new PaymentAttempt
        {
            PaymentIntentId = hannaPaid.Id,
            MerchantId = merchantA,
            ProviderCode = "TELEBIRR",
            Status = "succeeded",
            Amount = 15000,
            Currency = "ETB",
            ProviderReference = "TEL-REF-11",
            StartedAt = older,
            CompletedAt = older.AddMinutes(2)
        });

        await db.SaveChangesAsync();
        return (merchantA, merchantB, hanna, dawit);
    }

    [Fact]
    public async Task ListIntents_Should_Return_Only_Authenticated_Merchant_Transactions()
    {
        using var db = CreateDb();
        var (merchantA, merchantB, _, _) = await SeedAsync(db);
        var service = CreateIntentService(db);

        var result = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, null, null, null));

        Assert.Equal(3, result.TotalCount);
        Assert.All(result.Items, item => Assert.Equal(merchantA, item.MerchantId));
        Assert.DoesNotContain(result.Items, item => item.OrderReference == "ORD-OTHER");

        var other = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantB, null, null, null, null));
        Assert.Single(other.Items);
        Assert.Equal("ORD-OTHER", other.Items[0].OrderReference);
        Assert.DoesNotContain(other.Items, item => item.MerchantId == merchantA);
    }

    [Fact]
    public async Task ListIntents_Should_Paginate_Filter_Search_And_Sort()
    {
        using var db = CreateDb();
        var (merchantA, _, _, _) = await SeedAsync(db);
        var service = CreateIntentService(db);

        var page1 = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, null, null, null, 1, 2));
        Assert.Equal(3, page1.TotalCount);
        Assert.Equal(2, page1.Items.Count);
        Assert.Equal(2, page1.TotalPages);
        Assert.Equal("ORD-HANNA-2", page1.Items[0].OrderReference);

        var page2 = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, null, null, null, 2, 2));
        Assert.Single(page2.Items);

        var pending = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, "pending", null, null, null));
        Assert.Single(pending.Items);
        Assert.Equal("pending", pending.Items[0].Status);

        var byRef = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, null, null, "ORD-DAWIT-1"));
        Assert.Single(byRef.Items);
        Assert.Equal("ORD-DAWIT-1", byRef.Items[0].TransactionReference);

        var byProvider = await service.ListIntentsAsync(
            new PaymentIntentListQuery(merchantA, null, null, null, null, 1, 20, "MPESA"));
        Assert.Single(byProvider.Items);
        Assert.Equal("MPESA", byProvider.Items[0].ProviderCode);

        var from = DateTime.UtcNow.AddHours(-2);
        var recent = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, from, null, null));
        Assert.Single(recent.Items);
        Assert.Equal("ORD-HANNA-2", recent.Items[0].OrderReference);

        var byAmount = await service.ListIntentsAsync(
            new PaymentIntentListQuery(merchantA, null, null, null, null, 1, 20, null, "amount", "desc"));
        Assert.Equal(25000, byAmount.Items[0].Amount);
        Assert.Equal(5000, byAmount.Items[^1].Amount);
    }

    [Fact]
    public async Task ListIntents_Should_Include_Masked_Customer_And_Completion_Without_Secrets()
    {
        using var db = CreateDb();
        var (merchantA, _, _, _) = await SeedAsync(db);
        var service = CreateIntentService(db);

        var result = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, null, null, null, "ORD-HANNA-1"));
        var item = Assert.Single(result.Items);

        Assert.Equal("Hanna Tadesse", item.CustomerName);
        Assert.Equal(ContactMasking.MaskEmail("hanna@example.com"), item.CustomerEmailMasked);
        Assert.DoesNotContain("hanna@example.com", item.CustomerEmailMasked);
        Assert.NotNull(item.CompletedAtUtc);
        Assert.Equal("TELEBIRR", item.PaymentMethod);
        Assert.Equal("ORD-HANNA-1", item.TransactionReference);
    }

    [Fact]
    public async Task ListIntents_Should_Return_Empty_Page_When_No_Matches()
    {
        using var db = CreateDb();
        var (merchantA, _, _, _) = await SeedAsync(db);
        var service = CreateIntentService(db);

        var result = await service.ListIntentsAsync(new PaymentIntentListQuery(merchantA, "refunded", null, null, null));

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Items);
        Assert.Equal(1, result.Page);
    }

    [Fact]
    public async Task CreateIntent_Should_Upsert_Customer_And_Reuse_On_Duplicate_Email()
    {
        using var db = CreateDb();
        var service = CreateIntentService(db);
        var merchantId = Guid.NewGuid();

        var first = await service.CreateIntentAsync(new CreatePaymentIntentRequestDto
        {
            MerchantId = merchantId,
            Amount = 1000,
            IdempotencyKey = "k1",
            CustomerName = "Liya Ayele",
            CustomerEmail = "liya@example.com",
            CustomerPhone = "+251934009011"
        });

        var second = await service.CreateIntentAsync(new CreatePaymentIntentRequestDto
        {
            MerchantId = merchantId,
            Amount = 2000,
            IdempotencyKey = "k2",
            CustomerName = "Liya Ayele",
            CustomerEmail = "liya@example.com"
        });

        Assert.Equal(1, await db.Customers.CountAsync(c => c.MerchantId == merchantId));
        var intent1 = await db.PaymentIntents.SingleAsync(i => i.Id == first.Id);
        var intent2 = await db.PaymentIntents.SingleAsync(i => i.Id == second.Id);
        Assert.NotNull(intent1.CustomerId);
        Assert.Equal(intent1.CustomerId, intent2.CustomerId);
    }

    [Fact]
    public async Task ListCustomers_Should_Deduplicate_Paginate_Search_Sort_And_Isolate_Merchants()
    {
        using var db = CreateDb();
        var (merchantA, merchantB, hanna, dawit) = await SeedAsync(db);
        var service = new MerchantCustomerQueryService(db);

        var all = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, null, "recent", "desc"));
        Assert.Equal(2, all.TotalCount);
        Assert.Equal(hanna.Id, all.Items[0].Id);
        Assert.Equal(2, all.Items.Single(c => c.Id == hanna.Id).TransactionCount);
        Assert.Equal(1, all.Items.Single(c => c.Id == dawit.Id).TransactionCount);
        Assert.DoesNotContain(all.Items, c => c.MerchantId == merchantB);
        Assert.DoesNotContain("hanna@example.com", all.Items.Single(c => c.Id == hanna.Id).MaskedEmail);
        Assert.Contains("***", all.Items.Single(c => c.Id == hanna.Id).MaskedEmail);

        var page1 = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, null, "name", "asc", 1, 1));
        Assert.Equal(2, page1.TotalCount);
        Assert.Single(page1.Items);
        Assert.Equal(dawit.Name, page1.Items[0].Name);

        var search = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, "hanna", null, null));
        Assert.Single(search.Items);
        Assert.Equal(hanna.Id, search.Items[0].Id);

        var phoneSearch = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, "928884120", null, null));
        Assert.Single(phoneSearch.Items);
        Assert.Equal(dawit.Id, phoneSearch.Items[0].Id);

        var byCount = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, null, "transactions", "desc"));
        Assert.Equal(hanna.Id, byCount.Items[0].Id);

        var other = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantB, null, null, null));
        Assert.Single(other.Items);
        Assert.Equal("Secret Other", other.Items[0].Name);
        Assert.DoesNotContain(other.Items, c => c.Id == hanna.Id || c.Id == dawit.Id);
    }

    [Fact]
    public async Task ListCustomers_Should_Return_Empty_When_Merchant_Has_No_Customers()
    {
        using var db = CreateDb();
        await SeedAsync(db);
        var service = new MerchantCustomerQueryService(db);

        var result = await service.ListCustomersAsync(new MerchantCustomerListQuery(Guid.NewGuid(), null, null, null));

        Assert.Equal(0, result.TotalCount);
        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task ListCustomers_Supplied_Foreign_MerchantId_Cannot_See_Other_Merchant_Data()
    {
        using var db = CreateDb();
        var (merchantA, merchantB, _, _) = await SeedAsync(db);
        var service = new MerchantCustomerQueryService(db);

        var asB = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantB, null, null, null));
        var asA = await service.ListCustomersAsync(new MerchantCustomerListQuery(merchantA, null, null, null));

        Assert.All(asB.Items, c => Assert.Equal(merchantB, c.MerchantId));
        Assert.All(asA.Items, c => Assert.Equal(merchantA, c.MerchantId));
        Assert.Empty(asA.Items.Select(c => c.Id).Intersect(asB.Items.Select(c => c.Id)));
    }

    private sealed class ListTestRiskService : IRiskService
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

    private sealed class ListTestProviderAdapter : IProviderAdapter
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
}
