using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Merchants.Implementation;
using AllTech.Merchants.Implementation.HttpClients;
using Xunit;

namespace AllTech.Tests.Unit;

public class PaymentEnvironmentHandlerTests
{
    private sealed class CapturingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static async Task<string?> SendAsync(HttpContext? inbound, Action<HttpRequestMessage>? configureRequest = null)
    {
        var accessor = new HttpContextAccessor { HttpContext = inbound };
        var capture = new CapturingHandler();
        using var invoker = new HttpMessageInvoker(new PaymentEnvironmentHandler(accessor) { InnerHandler = capture });

        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/payments/ledger/merchants/x/balance");
        configureRequest?.Invoke(request);

        await invoker.SendAsync(request, CancellationToken.None);

        return capture.Request?.Headers.TryGetValues(PaymentEnvironmentHandler.HeaderName, out var values) == true
            ? string.Join(",", values)
            : capture.Request?.Headers.ToString();
    }

    [Fact]
    public async Task ForwardsSandboxModeToPaymentService()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers[PaymentEnvironmentHandler.HeaderName] = "Sandbox";

        Assert.Equal("Sandbox", await SendAsync(context));
    }

    [Fact]
    public async Task DefaultsToLiveWhenCallerIsNotInTestMode()
    {
        Assert.Equal("Live", await SendAsync(new DefaultHttpContext()));
    }

    [Fact]
    public async Task ApiKeyPrefixWinsOverSpoofedEnvironmentHeader()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Api-Key"] = "sk_test_0123456789abcdef";
        context.Request.Headers[PaymentEnvironmentHandler.HeaderName] = "Live";

        Assert.Equal("Sandbox", await SendAsync(context));
    }

    [Fact]
    public async Task OverwritesAnEnvironmentHeaderSuppliedOnTheOutgoingRequest()
    {
        var environment = await SendAsync(
            new DefaultHttpContext(),
            request => request.Headers.TryAddWithoutValidation(PaymentEnvironmentHandler.HeaderName, "Sandbox"));

        Assert.Equal("Live", environment);
    }

    [Fact]
    public async Task RequestsOutsideOfAWebRequestAreTreatedAsLive()
    {
        Assert.Equal("Live", await SendAsync(null));
    }

    [Fact]
    public void PaymentApiClientIsRegisteredWithTheEnvironmentHandler()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddMerchantImplementation();

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<IPaymentApiClient>());
    }
}
