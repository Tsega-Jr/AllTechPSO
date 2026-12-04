using System.Net.Http.Headers;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace AllTech.Admin.Implementation.HttpClients;

public class MerchantApiClient(HttpClient httpClient, ILogger<MerchantApiClient> logger) : IMerchantApiClient
{
    public async Task<HttpResponseMessage> ForwardAsync(
        HttpRequest incomingRequest,
        string targetRelativePath,
        CancellationToken cancellationToken = default)
    {
        var targetUri = targetRelativePath.TrimStart('/');
        if (incomingRequest.QueryString.HasValue)
        {
            targetUri += incomingRequest.QueryString.Value;
        }

        using var outgoing = new HttpRequestMessage(new HttpMethod(incomingRequest.Method), targetUri);

        // Forward Authorization Bearer token
        if (incomingRequest.Headers.TryGetValue("Authorization", out var authHeader))
        {
            outgoing.Headers.TryAddWithoutValidation("Authorization", authHeader.ToArray());
        }

        // Forward correlation and request IDs
        if (incomingRequest.Headers.TryGetValue("X-Correlation-Id", out var corrHeader))
        {
            outgoing.Headers.TryAddWithoutValidation("X-Correlation-Id", corrHeader.ToArray());
        }

        if (incomingRequest.Headers.TryGetValue("X-Request-Id", out var reqHeader))
        {
            outgoing.Headers.TryAddWithoutValidation("X-Request-Id", reqHeader.ToArray());
        }

        // Forward document access token if passed in header
        if (incomingRequest.Headers.TryGetValue("X-Document-Token", out var docTokenHeader))
        {
            outgoing.Headers.TryAddWithoutValidation("X-Document-Token", docTokenHeader.ToArray());
        }

        // Forward Origin and X-Forwarded-For
        if (incomingRequest.Headers.TryGetValue("Origin", out var originHeader))
        {
            outgoing.Headers.TryAddWithoutValidation("Origin", originHeader.ToArray());
        }

        var clientIp = incomingRequest.HttpContext.Connection.RemoteIpAddress?.ToString();
        if (!string.IsNullOrWhiteSpace(clientIp))
        {
            outgoing.Headers.TryAddWithoutValidation("X-Forwarded-For", clientIp);
        }

        // Copy body if state-changing
        if (HttpMethods.IsPost(incomingRequest.Method) ||
            HttpMethods.IsPut(incomingRequest.Method) ||
            HttpMethods.IsPatch(incomingRequest.Method))
        {
            incomingRequest.EnableBuffering();
            incomingRequest.Body.Position = 0;
            var streamContent = new StreamContent(incomingRequest.Body);
            if (!string.IsNullOrWhiteSpace(incomingRequest.ContentType))
            {
                streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(incomingRequest.ContentType);
            }
            outgoing.Content = streamContent;
        }

        try
        {
            return await httpClient.SendAsync(outgoing, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to forward request to Merchant.Api at {TargetUri}", targetUri);
            throw;
        }
    }

    public async Task<HttpResponseMessage> PostAsync(
        string targetRelativePath,
        string jsonBody,
        string? authorizationHeader,
        string? correlationId,
        CancellationToken cancellationToken = default)
    {
        var targetUri = targetRelativePath.TrimStart('/');
        var outbound = new HttpRequestMessage(HttpMethod.Post, targetUri)
        {
            Content = new StringContent(jsonBody ?? "{}", Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(authorizationHeader))
            outbound.Headers.TryAddWithoutValidation("Authorization", authorizationHeader);
        if (!string.IsNullOrWhiteSpace(correlationId))
            outbound.Headers.TryAddWithoutValidation("X-Correlation-Id", correlationId);

        try
        {
            return await httpClient.SendAsync(outbound, HttpCompletionOption.ResponseContentRead, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to send POST request to Merchant.Api at {TargetUri}", targetUri);
            throw;
        }
    }
}
