using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Implementation.HttpClients;

/// <summary>
/// Stamps every outgoing Payment API request with the environment the caller is operating in
/// (<c>X-Environment: Sandbox</c> or <c>X-Environment: Live</c>) so the Payment module can serve
/// demo data/operations in test mode and real data in live mode.
/// The value is resolved server-side by <see cref="EnvironmentContext"/> from the inbound request
/// (API key prefix wins over the portal header/query), so a client cannot simply claim live mode.
/// Outside of a request scope (background work, health checks) the request is treated as live.
/// </summary>
public sealed class PaymentEnvironmentHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    public const string HeaderName = EnvironmentContext.HeaderName;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var environment = new EnvironmentContext(httpContextAccessor);

        // Always overwrite: a caller-supplied value must never reach the Payment module unchecked.
        request.Headers.Remove(HeaderName);
        request.Headers.TryAddWithoutValidation(HeaderName, environment.IsSandbox ? "Sandbox" : "Live");

        return base.SendAsync(request, cancellationToken);
    }
}
