using Microsoft.AspNetCore.Http;

namespace AllTech.Admin.Implementation.HttpClients;

/// <summary>
/// Cross-module HTTP client forwarding Admin Portal merchant requests to Merchant.Api.
/// Preserves caller Bearer token, client IP, and query string.
/// </summary>
public interface IMerchantApiClient
{
    Task<HttpResponseMessage> ForwardAsync(
        HttpRequest incomingRequest,
        string targetRelativePath,
        CancellationToken cancellationToken = default);

    Task<HttpResponseMessage> PostAsync(
        string targetRelativePath,
        string jsonBody,
        string? authorizationHeader,
        string? correlationId,
        CancellationToken cancellationToken = default);
}
