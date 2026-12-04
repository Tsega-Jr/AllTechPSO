using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Shared.Http;

namespace AllTech.Tests.Unit;

// Changes process-wide environment variables: must not run alongside other tests.
[Collection(ProcessEnvironmentCollection.Name)]
public class SimulatedCheckoutRedirectTests
{
    private static readonly IEnvironmentContext Sandbox = new FakeEnvironmentContext(isSandbox: true);

    private static HttpClient NoNetworkClient() =>
        new(new FailingHandler())
        {
            BaseAddress = new Uri("https://provider.test/")
        };

    private static CreatePaymentRequestDto SandboxRequestWithoutReturnUrl() => new()
    {
        AmountMinorUnits = 25000,
        Currency = "ETB",
        PaymentReference = "ATT-20261109-001",
        AppId = "AllTech-core",
        NotifyUrl = "/api/v1/payments/webhooks/TEST",
        ReturnUrl = string.Empty,
        MerchantName = "Test Merchant",
        CustomerPhone = "+251911223344",
        IsSandbox = true
    };

    private const string CheckoutBase = "https://checkout.example.test";

    [Theory]
    [InlineData("mpesa")]
    [InlineData("awash")]
    [InlineData("cbebirr")]
    [InlineData("cybersource")]
    public async Task Simulated_Redirect_Without_Return_Url_Points_At_Checkout_App(string provider)
    {
        var previous = Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL");
        Environment.SetEnvironmentVariable("AllTech_CHECKOUT_URL", CheckoutBase + "/");
        try
        {
            var request = SandboxRequestWithoutReturnUrl();
            var redirect = provider switch
            {
                "mpesa" => (await new MpesaAdapter(NoNetworkClient(), Sandbox, NullLogger<MpesaAdapter>.Instance)
                    .CreatePaymentAsync(request)).RedirectUrl,
                "awash" => (await new AwashAdapter(NoNetworkClient(), Sandbox, NullLogger<AwashAdapter>.Instance)
                    .CreatePaymentAsync(request)).RedirectUrl,
                "cbebirr" => (await new CbeBirrAdapter(NoNetworkClient(), Sandbox, NullLogger<CbeBirrAdapter>.Instance)
                    .CreatePaymentAsync(request)).RedirectUrl,
                _ => (await new CybersourceAdapter(NoNetworkClient(), Sandbox, NullLogger<CybersourceAdapter>.Instance)
                    .CreatePaymentAsync(request)).RedirectUrl,
            };

            Assert.NotNull(redirect);
            Assert.StartsWith(CheckoutBase + "/checkout/simulated/", redirect);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AllTech_CHECKOUT_URL", previous);
        }
    }
}

/// <summary>Fails any outbound call, so a test can prove the simulated path never reaches the network.</summary>
file sealed class FailingHandler : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
}
