using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.BackgroundServices;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Tests.Unit;

public class PendingPaymentRecoveryTests
{
    private const long Due = 20_000;

    private sealed class ScriptedProvider(string code) : IProviderAdapter
    {
        public string ProviderCode => code;
        public ProviderType ProviderType => ProviderType.MobileMoney;
        public bool Paid { get; set; }
        public int Queries { get; private set; }

        public Task<CreatePaymentResultDto> CreatePaymentAsync(CreatePaymentRequestDto request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public Task<ProviderPaymentStatusDto> QueryPaymentAsync(string providerReference, CancellationToken cancellationToken = default)
        {
            Queries++;
            return Task.FromResult(new ProviderPaymentStatusDto
            {
                IsPaid = Paid,
                ProviderReference = providerReference,
                RawStatus = Paid ? "COMPLETED" : "PENDING"
            });
        }

        public Task<ProviderEventDto> ParseWebhookAsync(string rawBody, IHeaderDictionary headers, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }

    private sealed class Harness
    {
        public ServiceProvider Services { get; }
        public ScriptedProvider Telebirr { get; } = new("TELEBIRR");
        public ScriptedProvider Mpesa { get; } = new("MPESA");
        public PendingPaymentRecovery Job { get; }

        public Harness()
        {
            var dbName = Guid.NewGuid().ToString();
            var services = new ServiceCollection();
            services.AddDbContext<PaymentDbContext>(o => o.UseInMemoryDatabase(dbName));
            services.AddSingleton<IProviderAdapter>(Telebirr);
            services.AddSingleton<IProviderAdapter>(Mpesa);
            services.AddScoped<IPaymentIntentService>(sp => new PaymentIntentService(
                sp.GetRequiredService<PaymentDbContext>(), sp.GetServices<IProviderAdapter>(),
                null!, null!, null!, null!, null!, new ReturnSignatureService(), new TestEnvironmentContext(), NullLogger<PaymentIntentService>.Instance));
            services.AddScoped<IPaymentStatusService>(sp => new PaymentStatusService(
                sp.GetRequiredService<PaymentDbContext>(), sp.GetServices<IProviderAdapter>(),
                sp.GetRequiredService<IPaymentIntentService>(), NullLogger<PaymentStatusService>.Instance));
            Services = services.BuildServiceProvider();
            Job = new PendingPaymentRecovery(Services.GetRequiredService<IServiceScopeFactory>(), NullLogger<PendingPaymentRecovery>.Instance);
        }

        public async Task<Guid> PaymentAsync(string provider, DateTime startedAt, DateTime? expiresAt, string status = "pending")
        {
            using var scope = Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
            var intent = new PaymentIntent { MerchantId = Guid.NewGuid(), Amount = Due, Status = status, ExpiresAt = expiresAt };
            db.PaymentIntents.Add(intent);
            db.PaymentAttempts.Add(new PaymentAttempt
            {
                PaymentIntentId = intent.Id,
                MerchantId = intent.MerchantId,
                ProviderCode = provider,
                ProviderReference = $"REF-{intent.Id:N}",
                Amount = Due,
                Status = "pending",
                StartedAt = startedAt
            });
            await db.SaveChangesAsync();
            return intent.Id;
        }

        public async Task<string> StatusOf(Guid id)
        {
            using var scope = Services.CreateScope();
            return (await scope.ServiceProvider.GetRequiredService<PaymentDbContext>().PaymentIntents.AsNoTracking().SingleAsync(i => i.Id == id)).Status;
        }
    }

    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public async Task LostCallbackIsRecoveredWhenTheProviderSaysPaid()
    {
        var h = new Harness { Telebirr = { Paid = true } };
        var id = await h.PaymentAsync("TELEBIRR", Now.AddMinutes(-3), Now.AddMinutes(25));

        await h.Job.RunOnceAsync(Now);

        Assert.Equal("succeeded", await h.StatusOf(id));
        Assert.Equal(1, h.Telebirr.Queries);
    }

    [Fact]
    public async Task FreshPaymentsAreLeftAlone()
    {
        var h = new Harness { Telebirr = { Paid = true } };
        var id = await h.PaymentAsync("TELEBIRR", Now.AddSeconds(-30), Now.AddMinutes(29));

        await h.Job.RunOnceAsync(Now);

        Assert.Equal("pending", await h.StatusOf(id));
        Assert.Equal(0, h.Telebirr.Queries);
    }

    [Fact]
    public async Task EachPaymentIsRecheckedAtMostEveryTwoMinutes()
    {
        var h = new Harness();
        await h.PaymentAsync("TELEBIRR", Now.AddMinutes(-3), Now.AddMinutes(25));

        await h.Job.RunOnceAsync(Now);
        await h.Job.RunOnceAsync(Now.AddMinutes(1));
        Assert.Equal(1, h.Telebirr.Queries);

        await h.Job.RunOnceAsync(Now.AddMinutes(2));
        Assert.Equal(2, h.Telebirr.Queries);
    }

    [Fact]
    public async Task UnpaidPaymentPastItsDeadlineIsExpiredAfterAFinalCheck()
    {
        var h = new Harness();
        var id = await h.PaymentAsync("TELEBIRR", Now.AddMinutes(-40), Now.AddMinutes(-10));

        var (_, expired) = await h.Job.RunOnceAsync(Now);

        Assert.Equal(1, expired);
        Assert.Equal("expired", await h.StatusOf(id));
        Assert.Equal(1, h.Telebirr.Queries);
    }

    [Fact]
    public async Task PaymentPaidAtTheLastMomentIsNotExpired()
    {
        var h = new Harness { Telebirr = { Paid = true } };
        var id = await h.PaymentAsync("TELEBIRR", Now.AddMinutes(-40), Now.AddMinutes(-10));

        var (_, expired) = await h.Job.RunOnceAsync(Now);

        Assert.Equal(0, expired);
        Assert.Equal("succeeded", await h.StatusOf(id));
    }

    [Fact]
    public async Task DeadlineGraceIsRespected()
    {
        var h = new Harness();
        var id = await h.PaymentAsync("TELEBIRR", Now.AddMinutes(-33), Now.AddMinutes(-2));

        await h.Job.RunOnceAsync(Now);

        Assert.Equal("pending", await h.StatusOf(id));
    }

    [Fact]
    public async Task StubProvidersAreNeverQueriedButStillExpire()
    {
        var h = new Harness { Mpesa = { Paid = true } }; // a stub "paid" answer must not count
        var open = await h.PaymentAsync("MPESA", Now.AddMinutes(-10), Now.AddMinutes(20));
        var overdue = await h.PaymentAsync("MPESA", Now.AddMinutes(-40), Now.AddMinutes(-10));

        await h.Job.RunOnceAsync(Now);

        Assert.Equal(0, h.Mpesa.Queries);
        Assert.Equal("pending", await h.StatusOf(open));
        Assert.Equal("expired", await h.StatusOf(overdue));
    }

    [Theory]
    [InlineData("authorized")]
    [InlineData("succeeded")]
    [InlineData("failed")]
    public async Task OnlyOpenPaymentsExpire(string status)
    {
        var h = new Harness();
        var id = await h.PaymentAsync("MPESA", Now.AddMinutes(-40), Now.AddMinutes(-10), status);

        await h.Job.RunOnceAsync(Now);

        Assert.Equal(status, await h.StatusOf(id));
    }
}
