using System.Net;
using AllTech.Shared.Security;

namespace AllTech.Tests.Unit;

public class OutboundUrlGuardTests
{
    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("196.188.1.1", true)]
    [InlineData("172.32.0.1", true)]
    [InlineData("2001:4860:4860::8888", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.0.0.5", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("169.254.169.254", false)] // cloud metadata
    [InlineData("100.64.0.1", false)]      // carrier-grade NAT
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd12:3456::1", false)]
    [InlineData("::ffff:10.0.0.1", false)] // IPv4-mapped private
    [InlineData("::ffff:127.0.0.1", false)]
    public void ClassifiesAddresses(string address, bool isPublic)
        => Assert.Equal(isPublic, OutboundUrlGuard.IsPublic(IPAddress.Parse(address)));

    [Theory]
    [InlineData("http://127.0.0.1:9/")]
    [InlineData("http://localhost:9/")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://[::1]:9/")]
    public async Task RefusesToConnectToInternalAddresses(string url)
    {
        using var client = new HttpClient(OutboundUrlGuard.CreateHandler(allowPrivateTargets: false));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(url));

        Assert.Contains("does not resolve to a public internet address", ex.ToString());
    }

    [Fact]
    public async Task DevelopmentModeMayReachLocalReceivers()
    {
        // Allowed through the guard; nothing listens on port 9, so the failure is an ordinary connection error.
        using var client = new HttpClient(OutboundUrlGuard.CreateHandler(allowPrivateTargets: true));

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("http://127.0.0.1:9/"));

        Assert.DoesNotContain("does not resolve to a public internet address", ex.ToString());
    }

    [Fact]
    public void RedirectsAreNeverFollowed()
        => Assert.False(OutboundUrlGuard.CreateHandler(allowPrivateTargets: false).AllowAutoRedirect);
}
