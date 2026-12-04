using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using AllTech.Payments.Api.Security;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;

namespace AllTech.Tests.Unit;

/// <summary>
/// The Payment API is reachable through the public web gateway, so every route decides who may call
/// it: the checkout page (by token), other AllTech modules (internal key), staff (with a permission) or a
/// merchant's server (its secret API key, for its own data only). Nothing is trusted from the URL alone.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public class PaymentAccessTests : IDisposable
{
    private const string InternalKey = "test-internal-key";
    private static readonly Guid MerchantA = Guid.NewGuid();
    private static readonly Guid MerchantB = Guid.NewGuid();
    private readonly string? _previousCheckoutKey;

    public PaymentAccessTests()
    {
        _previousCheckoutKey = Environment.GetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable);
        Environment.SetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable, Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 7)).ToArray()));
    }

    public void Dispose() => Environment.SetEnvironmentVariable(CheckoutLinkCipher.KeyEnvironmentVariable, _previousCheckoutKey);

    private sealed class Production : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "Payment.Api";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class Keys : IMerchantApiClient
    {
        public bool Down { get; set; }

        public Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
            => Task.FromResult(Down ? ApiKeyVerificationResult.CannotCheck : apiKey switch
            {
                "sk_test_merchant_a" => new ApiKeyVerificationResult(new VerifiedApiKeyDto(Guid.NewGuid(), MerchantA, true), false),
                "sk_test_merchant_b" => new ApiKeyVerificationResult(new VerifiedApiKeyDto(Guid.NewGuid(), MerchantB, true), false),
                _ => ApiKeyVerificationResult.Invalid
            });

        public Task<MerchantProfileDto?> GetMerchantAsync(Guid merchantId, CancellationToken cancellationToken = default) => Task.FromResult<MerchantProfileDto?>(null);
        public Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(Guid merchantId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<RegisteredWebhookEndpointDto>?>([]);
        public Task<bool> ReportWebhookDeliveryAsync(WebhookDeliveryReportDto report, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }

    private sealed record Call(int? Status, bool Reached, IDictionary<string, object?> Arguments);

    private readonly Keys _keys = new();
    private readonly PaymentDbContext _db = new(new DbContextOptionsBuilder<PaymentDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private async Task<Call> InvokeAsync(
        PaymentAccessAttribute rule,
        Dictionary<string, object?> args,
        ClaimsPrincipal? user = null,
        Dictionary<string, string>? headers = null)
    {
        var services = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Internal:ApiKey"] = InternalKey }).Build())
            .AddSingleton<IHostEnvironment>(new Production())
            .AddSingleton<IMerchantApiClient>(_keys)
            .AddSingleton(_db)
            .BuildServiceProvider();

        var http = new DefaultHttpContext { RequestServices = services, User = user ?? new ClaimsPrincipal(new ClaimsIdentity()) };
        foreach (var (name, value) in headers ?? [])
            http.Request.Headers[name] = value;

        var context = new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()), [], args!, controller: null!);
        var reached = false;
        await ((IAsyncActionFilter)rule.CreateInstance(services)).OnActionExecutionAsync(context, () =>
        {
            reached = true;
            return Task.FromResult(new ActionExecutedContext(context, [], controller: null!));
        });

        return new Call((context.Result as ObjectResult)?.StatusCode, reached, context.ActionArguments!);
    }

    private static ClaimsPrincipal User(string type, params string[] permissions)
        => new(new ClaimsIdentity(
            new[] { new Claim("sub", Guid.NewGuid().ToString()), new Claim("user_type", type) }
                .Concat(permissions.Select(p => new Claim("permission", p))), "Bearer"));

    private static readonly PaymentAccessAttribute MerchantData = new(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey)
    {
        StaffPermission = "payments.view",
        Merchant = PaymentMerchantSource.MerchantIdArgument
    };

    private static Dictionary<string, object?> ForMerchant(Guid id) => new() { ["merchantId"] = id };

    private static Dictionary<string, string> Bearer(string key) => new() { ["Authorization"] = $"Bearer {key}" };

    [Fact]
    public async Task NobodyAnonymousReadsMerchantData()
    {
        var call = await InvokeAsync(MerchantData, ForMerchant(MerchantA));

        Assert.False(call.Reached);
        Assert.Equal(401, call.Status);
    }

    [Fact]
    public async Task OtherModulesGetInWithTheInternalKeyOnly()
    {
        Assert.True((await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: new() { ["X-Internal-Key"] = InternalKey })).Reached);

        var wrong = await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: new() { ["X-Internal-Key"] = "guess" });
        Assert.False(wrong.Reached);
        Assert.Equal(403, wrong.Status);
    }

    [Fact]
    public async Task StaffNeedTheRoutesPermission()
    {
        Assert.True((await InvokeAsync(MerchantData, ForMerchant(MerchantA), User("Staff", "payments.view"))).Reached);

        var without = await InvokeAsync(MerchantData, ForMerchant(MerchantA), User("Staff", "merchants.view"));
        Assert.False(without.Reached);
        Assert.Equal(403, without.Status);
    }

    [Fact]
    public async Task StaffWhoMustSetUpTwoFactorAreStopped()
    {
        var user = User("Staff", "payments.view");
        ((ClaimsIdentity)user.Identity!).AddClaim(new Claim("mfa_setup_required", "true"));

        var call = await InvokeAsync(MerchantData, ForMerchant(MerchantA), user);

        Assert.False(call.Reached);
        Assert.Equal(403, call.Status);
    }

    [Fact]
    public async Task AMerchantUsersLoginIsNotStaffEvenWithAMatchingPermissionName()
    {
        var call = await InvokeAsync(MerchantData, ForMerchant(MerchantA), User("Merchant", "payments.view"));

        Assert.False(call.Reached);
        Assert.Equal(403, call.Status);
    }

    [Fact]
    public async Task AMerchantKeyReachesOnlyItsOwnMerchant()
    {
        Assert.True((await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: Bearer("sk_test_merchant_a"))).Reached);

        var other = await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: Bearer("sk_test_merchant_b"));
        Assert.False(other.Reached);
        Assert.Equal(404, other.Status); // never confirms another merchant's data exists
    }

    [Fact]
    public async Task UnknownKeyIsRejectedAndAnOutageIsNotBlamedOnTheKey()
    {
        var invalid = await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: new() { ["X-Api-Key"] = "sk_test_unknown" });
        Assert.Equal(401, invalid.Status);

        _keys.Down = true;
        var down = await InvokeAsync(MerchantData, ForMerchant(MerchantA), headers: Bearer("sk_test_merchant_a"));
        Assert.False(down.Reached);
        Assert.Equal(503, down.Status);
    }

    [Fact]
    public async Task AMerchantKeyReachesOnlyItsOwnPayments()
    {
        var ours = new PaymentIntent { MerchantId = MerchantA, Amount = 100 };
        var theirs = new PaymentIntent { MerchantId = MerchantB, Amount = 100 };
        _db.PaymentIntents.AddRange(ours, theirs);
        await _db.SaveChangesAsync();
        var rule = new PaymentAccessAttribute(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey)
        {
            StaffPermission = "payments.refund",
            Merchant = PaymentMerchantSource.IntentArgument
        };

        Assert.True((await InvokeAsync(rule, new() { ["id"] = ours.Id }, headers: Bearer("sk_test_merchant_a"))).Reached);
        Assert.Equal(404, (await InvokeAsync(rule, new() { ["id"] = theirs.Id }, headers: Bearer("sk_test_merchant_a"))).Status);
        Assert.Equal(404, (await InvokeAsync(rule, new() { ["id"] = Guid.NewGuid() }, headers: Bearer("sk_test_merchant_a"))).Status);
    }

    [Fact]
    public async Task CreatingAPaymentNeedsTheMerchantsOwnKey()
    {
        var rule = new PaymentAccessAttribute(PaymentCallers.Service | PaymentCallers.MerchantKey) { Merchant = PaymentMerchantSource.CreateIntentBody };

        var anonymous = await InvokeAsync(rule, new() { ["request"] = new CreatePaymentIntentRequestDto { MerchantId = MerchantA, Amount = 100 } });
        Assert.Equal(401, anonymous.Status);

        var someoneElses = await InvokeAsync(rule, new() { ["request"] = new CreatePaymentIntentRequestDto { MerchantId = MerchantA, Amount = 100 } }, headers: Bearer("sk_test_merchant_b"));
        Assert.False(someoneElses.Reached);

        // Without a merchant id in the body, the key decides whose payment it is.
        var filled = await InvokeAsync(rule, new() { ["request"] = new CreatePaymentIntentRequestDto { Amount = 100 } }, headers: Bearer("sk_test_merchant_a"));
        Assert.True(filled.Reached);
        Assert.Equal(MerchantA, ((CreatePaymentIntentRequestDto)filled.Arguments["request"]!).MerchantId);
    }

    [Fact]
    public async Task CheckoutPageReadsAPaymentByTokenButNotByRawId()
    {
        var intent = new PaymentIntent { MerchantId = MerchantA, Amount = 100 };
        _db.PaymentIntents.Add(intent);
        await _db.SaveChangesAsync();
        var rule = new PaymentAccessAttribute(PaymentCallers.Public | PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey)
        {
            StaffPermission = "payments.view",
            Merchant = PaymentMerchantSource.IntentArgument,
            PublicTokenArgument = "id"
        };

        Assert.True((await InvokeAsync(rule, new() { ["id"] = CheckoutLinkCipher.Encrypt(intent.Id) })).Reached);

        var raw = await InvokeAsync(rule, new() { ["id"] = intent.Id.ToString() });
        Assert.False(raw.Reached);
        Assert.Equal(401, raw.Status);

        var forged = await InvokeAsync(rule, new() { ["id"] = "p1.not-a-real-token" });
        Assert.False(forged.Reached);
    }

    [Fact]
    public void EveryRouteThatSkipsLoginDeclaresWhoMayCallIt()
    {
        // InternalPaymentCommandsController checks the internal key in each action itself.
        var exempt = new HashSet<string> { "InternalPaymentCommandsController" };
        var missing = typeof(PaymentAccessAttribute).Assembly.GetTypes()
            .Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract && !exempt.Contains(t.Name))
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .Where(m => m.GetCustomAttributes<Microsoft.AspNetCore.Mvc.Routing.HttpMethodAttribute>().Any())
                .Where(m => t.GetCustomAttribute<AllowAnonymousAttribute>() is not null || m.GetCustomAttribute<AllowAnonymousAttribute>() is not null)
                .Where(m => m.GetCustomAttribute<PaymentAccessAttribute>() is null && t.GetCustomAttribute<PaymentAccessAttribute>() is null)
                .Select(m => $"{t.Name}.{m.Name}"))
            .ToList();

        Assert.Empty(missing);
    }
}
