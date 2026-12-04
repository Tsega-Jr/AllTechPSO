using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;

namespace AllTech.Payments.Implementation.HttpClients;

public class MerchantApiClient(
    HttpClient httpClient,
    IMemoryCache memoryCache,
    ILogger<MerchantApiClient> logger) : IMerchantApiClient
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    // Short, so a rotated secret or a paused endpoint takes effect within seconds.
    private static readonly TimeSpan EndpointCacheDuration = TimeSpan.FromSeconds(30);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<string?> GetWebhookSigningSecretAsync(
        Guid merchantId,
        string callbackUrl,
        bool isSandbox,
        CancellationToken cancellationToken = default)
    {
        // Fail closed: without the internal key the secret cannot be fetched, so nothing is signed or sent.
        var internalKey = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
        if (merchantId == Guid.Empty || string.IsNullOrWhiteSpace(callbackUrl) || string.IsNullOrWhiteSpace(internalKey))
        {
            return null;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"internal/v1/merchants/{merchantId}/webhook-signing-secret" +
            $"?url={Uri.EscapeDataString(callbackUrl)}&sandbox={(isSandbox ? "true" : "false")}");
        request.Headers.Add("X-Internal-Key", internalKey.Trim());

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning(
                    "No webhook signing secret for merchant '{MerchantId}' (status {Status})",
                    merchantId, (int)response.StatusCode);
                return null;
            }

            var wrapper = await response.Content.ReadFromJsonAsync<ApiResponse<SigningSecretResponse>>(
                JsonOptions,
                cancellationToken);
            return wrapper?.Data?.Secret;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Failed to fetch webhook signing secret for merchant '{MerchantId}'", merchantId);
            return null;
        }
    }

    private sealed record SigningSecretResponse(string Secret);

    public async Task<MerchantProfileDto?> GetMerchantAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        if (merchantId == Guid.Empty)
        {
            return null;
        }

        var cacheKey = $"merchant_profile_{merchantId}";
        if (memoryCache.TryGetValue(cacheKey, out MerchantProfileDto? cached))
        {
            return cached;
        }

        try
        {
            var response = await httpClient.GetAsync(
                $"internal/v1/merchants/{merchantId}",
                cancellationToken);

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();

            var wrapper = await response.Content.ReadFromJsonAsync<ApiResponse<MerchantProfileDto>>(
                JsonOptions,
                cancellationToken);

            var profile = wrapper?.Data;
            if (profile is not null)
            {
                memoryCache.Set(cacheKey, profile, CacheDuration);
            }

            return profile;
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Failed to fetch merchant profile for '{MerchantId}' from Merchant.Api", merchantId);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error fetching merchant '{MerchantId}'", merchantId);
            return null;
        }
    }

    public async Task<IReadOnlyList<RegisteredWebhookEndpointDto>?> GetWebhookEndpointsAsync(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        if (merchantId == Guid.Empty)
        {
            return [];
        }

        var cacheKey = $"merchant_webhook_endpoints_{merchantId}";
        if (memoryCache.TryGetValue(cacheKey, out IReadOnlyList<RegisteredWebhookEndpointDto>? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            var response = await httpClient.GetAsync(
                $"internal/v1/merchants/{merchantId}/webhook-endpoints",
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var wrapper = await response.Content.ReadFromJsonAsync<ApiResponse<List<RegisteredWebhookEndpointDto>>>(
                JsonOptions,
                cancellationToken);
            IReadOnlyList<RegisteredWebhookEndpointDto> endpoints = wrapper?.Data ?? [];
            memoryCache.Set(cacheKey, endpoints, EndpointCacheDuration);
            return endpoints;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not fetch webhook endpoints for merchant '{MerchantId}' from Merchant.Api", merchantId);
            return null;
        }
    }

    public async Task<bool> ReportWebhookDeliveryAsync(
        WebhookDeliveryReportDto report,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("internal/v1/webhook-deliveries", report, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not report webhook delivery {DeliveryId} to Merchant.Api", report.DeliveryId);
            return false;
        }
    }

    public async Task<ApiKeyVerificationResult> VerifyApiKeyAsync(string apiKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apiKey) || !apiKey.Trim().StartsWith("sk_", StringComparison.Ordinal))
        {
            return ApiKeyVerificationResult.Invalid;
        }

        // Cache by the key's hash, never the key itself. Revocations take effect within a minute.
        var cacheKey = $"api_key_{AllTech.Shared.Security.ApiKeySecurity.HashKey(apiKey.Trim())}";
        if (memoryCache.TryGetValue(cacheKey, out ApiKeyVerificationResult? cached) && cached is not null)
        {
            return cached;
        }

        try
        {
            using var response = await httpClient.PostAsJsonAsync("internal/v1/api-keys/verify", new { apiKey = apiKey.Trim() }, cancellationToken);
            ApiKeyVerificationResult result;
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                result = ApiKeyVerificationResult.Invalid;
            }
            else
            {
                response.EnsureSuccessStatusCode();
                var wrapper = await response.Content.ReadFromJsonAsync<ApiResponse<VerifiedApiKeyDto>>(JsonOptions, cancellationToken);
                result = wrapper?.Data is { } key ? new ApiKeyVerificationResult(key, false) : ApiKeyVerificationResult.Invalid;
            }

            memoryCache.Set(cacheKey, result, result.Key is null ? TimeSpan.FromSeconds(15) : TimeSpan.FromSeconds(60));
            return result;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not verify an API key with Merchant.Api");
            return ApiKeyVerificationResult.CannotCheck;
        }
    }
}
