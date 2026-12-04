using System;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;

namespace AllTech.Payments.Implementation.Services.Webhooks;

/// <summary>
/// Serializes payment event payloads as JSON, computes an HMAC-SHA256
/// signature, and POSTs the signed webhook to merchant callback URLs.
///
/// Signature format:
///   Header: X-AllTech-Signature: sha256={hex}
///   Body:   raw JSON payload as sent
///   Computation: HMAC-SHA256(UTF-8(webhookSecret), UTF-8(rawJsonBody))
///
/// Merchants verify by:
///   1. Read X-AllTech-Signature header → strip "sha256=" prefix
///   2. HMAC-SHA256(their stored secret, raw body bytes) → hex
///   3. Constant-time compare
///
/// Owner: Rehimet Ahimed (Tk 2–13)
///
/// Retry policy: single attempt per call. The caller (PaymentIntentService
/// or OutboxProcessor) is responsible for retry orchestration.
/// </summary>
public class WebhookDeliveryService : IWebhookDeliveryService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<WebhookDeliveryService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public WebhookDeliveryService(
        HttpClient httpClient,
        ILogger<WebhookDeliveryService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    /// <inheritdoc/>
    public async Task<bool> DeliverAsync(
        string callbackUrl,
        string webhookSecret,
        WebhookPayloadDto payload,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callbackUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(webhookSecret);
        ArgumentNullException.ThrowIfNull(payload);

        // 1. Serialize the payload to JSON
        var jsonBody = JsonSerializer.Serialize(payload, JsonOptions);

        // 2. Compute HMAC-SHA256 signature
        var signature = ComputeHmacSha256(webhookSecret, jsonBody);
        var signatureHeader = $"sha256={signature}";

        // 3. Build the HTTP request
        var request = new HttpRequestMessage(HttpMethod.Post, callbackUrl)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
        };

        request.Headers.Add("X-AllTech-Signature", signatureHeader);
        request.Headers.Add("X-AllTech-Event", payload.EventType);
        request.Headers.Add("X-AllTech-Timestamp", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString());

        try
        {
            _logger.LogInformation(
                "Delivering webhook {EventType} for intent {IntentId} to {Url}",
                payload.EventType, payload.PaymentIntentId, callbackUrl);

            var response = await _httpClient.SendAsync(request, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                _logger.LogInformation(
                    "Webhook delivered successfully to {Url}, status={Status}",
                    callbackUrl, response.StatusCode);
                return true;
            }

            _logger.LogWarning(
                "Webhook delivery to {Url} returned {Status}",
                callbackUrl, response.StatusCode);
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Webhook delivery failed for {EventType} to {Url}",
                payload.EventType, callbackUrl);
            return false;
        }
    }

    /// <summary>
    /// Computes HMAC-SHA256 and returns the hex-encoded digest.
    /// </summary>
    private static string ComputeHmacSha256(string secret, string payload)
    {
        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);

        var hashBytes = HMACSHA256.HashData(keyBytes, payloadBytes);

        return Convert.ToHexStringLower(hashBytes);
    }
}
