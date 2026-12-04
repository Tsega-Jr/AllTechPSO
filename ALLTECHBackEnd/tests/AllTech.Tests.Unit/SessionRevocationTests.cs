using System.Net;
using System.Net.Http;
using System.Text;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

public class SessionRevocationTests
{
    private static (SessionRevocationChecker checker, List<HttpRequestMessage> sent) CheckerReturning(
        HttpStatusCode status, string body)
    {
        var sent = new List<HttpRequestMessage>();
        var handler = new Responder(request =>
        {
            sent.Add(request);
            return new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        });
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://identity.test/") };
        return (new SessionRevocationChecker(http, new MemoryCache(new MemoryCacheOptions()),
            NullLogger<SessionRevocationChecker>.Instance), sent);
    }

    [Fact]
    public async Task Revoked_Token_Is_Reported_As_Revoked()
    {
        var (checker, _) = CheckerReturning(HttpStatusCode.OK, "{\"success\":true,\"data\":{\"revoked\":true},\"error\":null}");
        Assert.True(await checker.IsRevokedAsync("jti-1"));
    }

    [Fact]
    public async Task Active_Token_Is_Not_Revoked_And_Sends_The_Internal_Key()
    {
        var (checker, sent) = CheckerReturning(HttpStatusCode.OK, "{\"success\":true,\"data\":{\"revoked\":false},\"error\":null}");
        Assert.False(await checker.IsRevokedAsync("jti-2"));
        Assert.True(sent[0].Headers.Contains(InternalApiKey.HeaderName));
        Assert.Contains("/internal/v1/sessions/jti-2/revoked", sent[0].RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task Answer_Is_Cached_Briefly()
    {
        var (checker, sent) = CheckerReturning(HttpStatusCode.OK, "{\"success\":true,\"data\":{\"revoked\":false},\"error\":null}");
        await checker.IsRevokedAsync("jti-3");
        await checker.IsRevokedAsync("jti-3");
        Assert.Single(sent);
    }

    [Fact]
    public async Task Failed_Check_Throws_So_The_Request_Fails_Closed()
    {
        var (checker, _) = CheckerReturning(HttpStatusCode.ServiceUnavailable, "{}");
        await Assert.ThrowsAsync<HttpRequestException>(() => checker.IsRevokedAsync("jti-4"));
    }

    private sealed class Responder(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(respond(request));
    }
}
