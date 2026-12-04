using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Payments.Implementation.HttpClients;

namespace AllTech.Tests.Unit;

public class WebhookSigningSecretTests
{
    private const string KeyVariable = "AllTech_INTERNAL_API_KEY";

    private static (MerchantApiClient client, List<HttpRequestMessage> sent) ClientReturning(
        HttpStatusCode status, string body)
    {
        var sent = new List<HttpRequestMessage>();
        var handler = new RecordingHandler(request =>
        {
            sent.Add(request);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://merchant.test/") };
        var client = new MerchantApiClient(http, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<MerchantApiClient>.Instance);
        return (client, sent);
    }

    private static async Task<string?> WithInternalKeyAsync(string? key, Func<Task<string?>> action)
    {
        var previous = Environment.GetEnvironmentVariable(KeyVariable);
        Environment.SetEnvironmentVariable(KeyVariable, key);
        try
        {
            return await action();
        }
        finally
        {
            Environment.SetEnvironmentVariable(KeyVariable, previous);
        }
    }

    [Fact]
    public async Task Returns_Null_And_Sends_Nothing_When_Internal_Key_Is_Missing()
    {
        var (client, sent) = ClientReturning(HttpStatusCode.OK, "{}");
        var secret = await WithInternalKeyAsync(null, () =>
            client.GetWebhookSigningSecretAsync(Guid.NewGuid(), "https://shop.test/hook", isSandbox: true));

        Assert.Null(secret);
        Assert.Empty(sent);
    }

    [Fact]
    public async Task Sends_Internal_Key_Header_And_Returns_The_Secret()
    {
        var (client, sent) = ClientReturning(HttpStatusCode.OK,
            "{\"success\":true,\"data\":{\"secret\":\"whsec_test_123\"},\"error\":null}");
        var secret = await WithInternalKeyAsync("internal-test-key", () =>
            client.GetWebhookSigningSecretAsync(Guid.NewGuid(), "https://shop.test/hook", isSandbox: true));

        Assert.Equal("whsec_test_123", secret);
        var request = Assert.Single(sent);
        Assert.Equal("internal-test-key", request.Headers.GetValues("X-Internal-Key").Single());
        Assert.Contains("sandbox=true", request.RequestUri!.Query);
    }

    [Fact]
    public async Task Returns_Null_When_No_Endpoint_Matches()
    {
        var (client, _) = ClientReturning(HttpStatusCode.NotFound, "{\"success\":false}");
        var secret = await WithInternalKeyAsync("internal-test-key", () =>
            client.GetWebhookSigningSecretAsync(Guid.NewGuid(), "https://shop.test/hook", isSandbox: false));

        Assert.Null(secret);
    }

    [Fact]
    public async Task Returns_Null_For_Empty_Merchant_Without_Calling_The_Merchant_Api()
    {
        var (client, sent) = ClientReturning(HttpStatusCode.OK, "{}");
        var secret = await WithInternalKeyAsync("internal-test-key", () =>
            client.GetWebhookSigningSecretAsync(Guid.Empty, "https://shop.test/hook", isSandbox: false));

        Assert.Null(secret);
        Assert.Empty(sent);
    }

    private sealed class RecordingHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
