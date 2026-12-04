using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Providers.Telebirr;
using AllTech.Shared.Http;
using Xunit;

namespace AllTech.Tests.Unit;

/// <summary>
/// Telebirr adapter contract tests (PAY-03-T01): RSA/SHA-256 signing,
/// honest failure semantics (no fabricated success), and the status-map
/// seam (DECISIONS D3). Uses generated test keys — no real credentials.
/// </summary>
// Changes process-wide environment variables: must not run alongside other tests.
[Collection(ProcessEnvironmentCollection.Name)]
public class TelebirrAdapterTests
{
    private static readonly IEnvironmentContext Sandbox = new FakeEnvironmentContext(isSandbox: true);
    private static readonly IEnvironmentContext Production = new FakeEnvironmentContext(isSandbox: false);

    private static (string PrivatePem, string PublicPem) GenerateKeyPair()
    {
        using var rsa = RSA.Create(2048);
        return (rsa.ExportPkcs8PrivateKeyPem(), rsa.ExportSubjectPublicKeyInfoPem());
    }

    private static TelebirrOptions ConfiguredOptions(string? privateKeyPem = null, string? publicKeyPem = null)
    {
        var (priv, pub) = GenerateKeyPair();
        return new TelebirrOptions
        {
            AppId = "test-app-id",
            ShortCode = "SC001",
            PrivateKeyPem = privateKeyPem ?? priv,
            PublicKeyPem = publicKeyPem ?? pub
        };
    }

    private static HttpClient ClientFor(Func<HttpRequestMessage, HttpResponseMessage> responder) =>
        new(new FakeHttpMessageHandler(responder)) { BaseAddress = new Uri("https://telebirr.test/") };

    private static CreatePaymentRequestDto Request(long amountMinorUnits = 25000) => new()
    {
        AmountMinorUnits = amountMinorUnits,
        Currency = "ETB",
        PaymentReference = "ATT-20261020-001",
        AppId = "AllTech-core",
        NotifyUrl = "/api/v1/payments/webhooks/TELEBIRR",
        ReturnUrl = "https://merchant.test/return",
        MerchantName = "Test Merchant",
        CustomerPhone = "+251911223344"
    };

    // ---- TelebirrRsaSigner -------------------------------------------------

    [Fact]
    public void Signer_RoundTrip_Sign_Then_Verify_Succeeds()
    {
        var (priv, pub) = GenerateKeyPair();
        var signer = new TelebirrRsaSigner(priv, pub);
        var parameters = new Dictionary<string, string>
        {
            ["appId"] = "test-app-id",
            ["outOrderNo"] = "ATT-1",
            ["totalAmount"] = "250.00"
        };

        var signature = signer.Sign(parameters);

        Assert.NotNull(signature);
        Assert.True(signer.Verify(parameters, signature));
    }

    [Fact]
    public void Signer_Tampered_Parameter_Fails_Verification()
    {
        var (priv, pub) = GenerateKeyPair();
        var signer = new TelebirrRsaSigner(priv, pub);
        var parameters = new Dictionary<string, string> { ["totalAmount"] = "250.00" };
        var signature = signer.Sign(parameters);

        var tampered = new Dictionary<string, string> { ["totalAmount"] = "999999.00" };

        Assert.False(signer.Verify(tampered, signature));
    }

    [Fact]
    public void Signer_Wrong_Key_Fails_Verification()
    {
        var (signingPriv, _) = GenerateKeyPair();
        var (_, otherPub) = GenerateKeyPair();
        var signer = new TelebirrRsaSigner(signingPriv, otherPub);
        var parameters = new Dictionary<string, string> { ["totalAmount"] = "250.00" };

        var signature = signer.Sign(parameters);

        Assert.False(signer.Verify(parameters, signature));
    }

    [Fact]
    public void Signer_Is_Deterministic_For_Identical_Parameters()
    {
        var (priv, pub) = GenerateKeyPair();
        var signer = new TelebirrRsaSigner(priv, pub);
        var parameters = new Dictionary<string, string> { ["totalAmount"] = "250.00" };

        // RSA PKCS#1 v1.5 signing is deterministic — the retry/dedup safety property.
        Assert.Equal(signer.Sign(parameters), signer.Sign(parameters));
    }

    [Fact]
    public void Canonicalize_Excludes_Empty_Values_And_Sorts_Keys_Ordinally()
    {
        var parameters = new Dictionary<string, string>
        {
            ["zeta"] = "3",
            ["alpha"] = "1",
            ["empty"] = "",
            ["null"] = " "
        };

        var canonical = TelebirrRsaSigner.Canonicalize(parameters);

        Assert.Equal("alpha=1&zeta=3", canonical);
    }

    [Fact]
    public void Signer_Without_Private_Key_Cannot_Sign()
    {
        var signer = new TelebirrRsaSigner(new TelebirrOptions());

        Assert.False(signer.CanSign);
        Assert.Null(signer.Sign(new Dictionary<string, string> { ["a"] = "1" }));
    }

    // ---- Adapter: honest failure semantics ---------------------------------

    [Fact]
    public async Task Create_Outside_Sandbox_Without_Credentials_Fails_Honestly()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("telebirr.not_configured", result.ErrorCode);
    }

    [Fact]
    public async Task Create_With_Server_Error_Returns_Failure_Not_Simulated_Success()
    {
        var options = ConfiguredOptions();
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError)),
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("provider.http_error", result.ErrorCode);
    }

    [Fact]
    public async Task Create_On_Provider_Timeout_Returns_Timeout_Failure_Never_Success()
    {
        var options = ConfiguredOptions();
        HttpClient TimeoutClient() => new(new ThrowingHandler(() => new TaskCanceledException()))
        {
            BaseAddress = new Uri("https://telebirr.test/")
        };
        var adapter = new TelebirrAdapter(
            TimeoutClient(),
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("provider.timeout", result.ErrorCode);
    }

    [Fact]
    public async Task Create_When_Unreachable_Returns_Unreachable_Failure()
    {
        var options = ConfiguredOptions();
        var adapter = new TelebirrAdapter(
            new HttpClient(new ThrowingHandler(() => new HttpRequestException("connection refused")))
            {
                BaseAddress = new Uri("https://telebirr.test/")
            },
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.False(result.Success);
        Assert.Equal("provider.unreachable", result.ErrorCode);
    }

    [Fact]
    public async Task Create_Sends_Signed_Payload_And_Maps_Success_Response()
    {
        string? seenBody = null;
        var options = ConfiguredOptions();
        var adapter = new TelebirrAdapter(
            ClientFor(req =>
            {
                seenBody = req.Content?.ReadAsStringAsync().GetAwaiter().GetResult();
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"code\":200,\"data\":{\"toPayUrl\":\"https://pay.telebirr.test/x\",\"tradeNo\":\"TB-98765\"}}",
                        System.Text.Encoding.UTF8,
                        "application/json")
                };
            }),
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.True(result.Success);
        Assert.Equal("TB-98765", result.ProviderReference);
        Assert.Equal("https://pay.telebirr.test/x", result.RedirectUrl);

        // The outbound payload must carry a non-empty RSA signature.
        Assert.NotNull(seenBody);
        Assert.Contains("\"sign\"", seenBody);
    }

    [Fact]
    public async Task Create_In_Sandbox_Returns_Simulated_Checkout()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Sandbox,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request());

        Assert.True(result.Success);
        Assert.StartsWith("TB-", result.ProviderReference);
    }

    [Fact]
    public async Task Create_In_Sandbox_Redirects_To_Hosted_Checkout_Not_Backend()
    {
        var previous = Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL");
        Environment.SetEnvironmentVariable("AllTech_CHECKOUT_URL", "https://checkout.example.test/");
        try
        {
            var adapter = new TelebirrAdapter(
                ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
                new TelebirrOptions(),
                new TelebirrRsaSigner(new TelebirrOptions()),
                Sandbox,
                NullLogger<TelebirrAdapter>.Instance);

            var result = await adapter.CreatePaymentAsync(Request());

            Assert.StartsWith("https://checkout.example.test/checkout/simulated/telebirr?tradeNo=", result.RedirectUrl);
            Assert.Contains(result.ProviderReference, result.RedirectUrl);
        }
        finally
        {
            Environment.SetEnvironmentVariable("AllTech_CHECKOUT_URL", previous);
        }
    }

    [Fact]
    public async Task Create_For_Sandbox_Intent_Simulates_Even_When_Environment_Is_Production()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request() with { IsSandbox = true });

        Assert.True(result.Success);
        Assert.StartsWith("TB-", result.ProviderReference);
    }

    [Fact]
    public async Task Create_For_Live_Intent_In_Production_Never_Simulates()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var result = await adapter.CreatePaymentAsync(Request() with { IsSandbox = false });

        Assert.False(result.Success);
    }

    // ---- Adapter: query honesty --------------------------------------------

    [Fact]
    public async Task Query_Without_Credentials_Never_Reports_Paid()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var status = await adapter.QueryPaymentAsync("TB-1");

        Assert.False(status.IsPaid);
    }

    [Fact]
    public async Task Query_Maps_Provider_Status_Through_The_Status_Map()
    {
        var options = ConfiguredOptions();
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    "{\"tradeStatus\":\"COMPLETED\",\"paidAmount\":250.00}",
                    System.Text.Encoding.UTF8,
                    "application/json")
            }),
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var status = await adapter.QueryPaymentAsync("TB-1");

        Assert.True(status.IsPaid);
        Assert.Equal("COMPLETED", status.RawStatus);
        Assert.Equal(25000, status.PaidAmountMinorUnits);
    }

    [Fact]
    public async Task Query_With_Unknown_Provider_Status_Reports_Not_Paid()
    {
        var options = ConfiguredOptions();
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"tradeStatus\":\"WEIRD_STATE\"}", System.Text.Encoding.UTF8, "application/json")
            }),
            options,
            new TelebirrRsaSigner(options),
            Production,
            NullLogger<TelebirrAdapter>.Instance);

        var status = await adapter.QueryPaymentAsync("TB-1");

        Assert.False(status.IsPaid);
        Assert.Equal("UNKNOWN", status.RawStatus);
    }

    // ---- Adapter: webhook normalization ------------------------------------

    [Fact]
    public async Task ParseWebhook_Missing_Status_Is_Unknown_Never_Completed()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);
        var raw = "{\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"TB-98765\",\"totalAmount\":150.50}";

        var evt = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());

        Assert.Equal("UNKNOWN", evt.TradeStatus);
    }

    [Fact]
    public async Task ParseWebhook_Raw_Status_Is_Normalized_To_Canonical_Vocabulary()
    {
        var adapter = new TelebirrAdapter(
            ClientFor(_ => new HttpResponseMessage(HttpStatusCode.OK)),
            new TelebirrOptions(),
            new TelebirrRsaSigner(new TelebirrOptions()),
            Production,
            NullLogger<TelebirrAdapter>.Instance);
        var raw = "{\"tradeStatus\":\"SUCCESS\",\"outOrderNo\":\"ATT-12345\",\"tradeNo\":\"TB-98765\",\"totalAmount\":150.50}";

        var evt = await adapter.ParseWebhookAsync(raw, new HeaderDictionary());

        // Raw "SUCCESS" normalizes to canonical COMPLETED (what the engine recognizes).
        Assert.Equal("COMPLETED", evt.TradeStatus);
        Assert.Equal(15050, evt.AmountMinorUnits);
    }

    // ---- Status map (D3 seam) ----------------------------------------------

    [Theory]
    [InlineData("COMPLETED", "COMPLETED")]
    [InlineData("SUCCESS", "COMPLETED")]
    [InlineData("PAID", "COMPLETED")]
    [InlineData("PENDING", "PENDING")]
    [InlineData("WAIT_BUYER_PAY", "PENDING")]
    [InlineData("FAILED", "FAILED")]
    [InlineData("DECLINED", "FAILED")]
    [InlineData("CANCELLED", "CANCELLED")]
    [InlineData("EXPIRED", "EXPIRED")]
    [InlineData("", "UNKNOWN")]
    [InlineData(null, "UNKNOWN")]
    [InlineData("SOMETHING_NEW", "UNKNOWN")]
    public void StatusMap_Normalizes_And_Never_Guesses_Success(string? raw, string expected)
    {
        Assert.Equal(expected, TelebirrStatusMap.Normalize(raw));
    }

    [Theory]
    [InlineData("COMPLETED", true)]
    [InlineData("PENDING", false)]
    [InlineData("FAILED", false)]
    [InlineData("UNKNOWN", false)]
    public void StatusMap_Only_Treats_Canonical_Completed_As_Terminal_Success(string status, bool expected)
    {
        Assert.Equal(expected, TelebirrStatusMap.IsTerminalSuccess(status));
    }

    // ---- Test helpers -------------------------------------------------------

    private sealed class ThrowingHandler(Func<Exception> factory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromException<HttpResponseMessage>(factory());
    }
}

file sealed class FakeHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(responder(request));
}
