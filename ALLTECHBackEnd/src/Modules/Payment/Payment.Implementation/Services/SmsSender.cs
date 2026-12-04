using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;

namespace AllTech.Payments.Implementation.Services;

public class SmsSender : ISmsSender
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<SmsSender> _logger;

    public SmsSender(HttpClient httpClient, IConfiguration configuration, ILogger<SmsSender> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<SmsSendResult> SendSmsAsync(SmsMessageRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.PhoneNumber))
            return new SmsSendResult(false, null, "Phone number is required.");

        if (string.IsNullOrWhiteSpace(request.Message))
            return new SmsSendResult(false, null, "Message text is required.");

        var normalizedPhone = NormalizeEthiopianPhone(request.PhoneNumber);
        if (normalizedPhone == null)
            return new SmsSendResult(false, null, $"Invalid Ethiopian phone number: {request.PhoneNumber}");

        // Live SMS is opt-in. Default off so no outbound AfroMessage (or any
        // other gateway) traffic is generated unless Sms:Enabled=true is set
        // explicitly in the environment's configuration overlay.
        if (!bool.TryParse(_configuration["Sms:Enabled"], out var smsEnabled) || !smsEnabled)
        {
            _logger.LogInformation("SMS gateway disabled (Sms:Enabled is not true); simulating delivery.");
            return LogConsoleSms(normalizedPhone, request.Message);
        }

        var apiUrl = _configuration["Sms:ApiUrl"] ?? _configuration["SMS:ApiUrl"] ?? _configuration["AFROMESSAGE_API_URL"];
        var apiKey = _configuration["Sms:ApiToken"] ?? _configuration["Sms:ApiKey"] ?? _configuration["SMS:ApiKey"] ?? _configuration["AFROMESSAGE_API_KEY"];

        if (string.IsNullOrWhiteSpace(apiUrl) || string.IsNullOrWhiteSpace(apiKey))
        {
            return LogConsoleSms(normalizedPhone, request.Message);
        }

        return await SendViaHttpGatewayAsync(apiUrl, apiKey, normalizedPhone, request.Message, request.SenderId, cancellationToken);
    }

    public static string? NormalizeEthiopianPhone(string rawPhone)
    {
        if (string.IsNullOrWhiteSpace(rawPhone)) return null;

        var clean = Regex.Replace(rawPhone.Trim(), @"[^\d+]", "");
        if (clean.StartsWith("+251") && clean.Length == 13) return clean;
        if (clean.StartsWith("251") && clean.Length == 12) return "+" + clean;
        if (clean.StartsWith("09") && clean.Length == 10) return "+251" + clean[1..];
        if (clean.StartsWith("07") && clean.Length == 10) return "+251" + clean[1..];
        if ((clean.StartsWith("9") || clean.StartsWith("7")) && clean.Length == 9) return "+251" + clean;

        return null;
    }

    private SmsSendResult LogConsoleSms(string phone, string message)
    {
        _logger.LogInformation("[SMS-SIMULATED] To: {Phone} | Message: \"{Message}\"", phone, message);
        return new SmsSendResult(true, $"sim_{Guid.NewGuid():N}", null);
    }

    private async Task<SmsSendResult> SendViaHttpGatewayAsync(
        string apiUrl, string apiKey, string phone, string message, string? senderId, CancellationToken cancellationToken)
    {
        try
        {
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, apiUrl);
            httpRequest.Headers.Add("Authorization", $"Bearer {apiKey}");

            var from = _configuration["Sms:IdentifierId"] ?? _configuration["SMS:IdentifierId"] ?? _configuration["SMS_FROM"];
            var sender = senderId ?? _configuration["Sms:SenderName"] ?? _configuration["SMS:SenderName"];

            var payload = new System.Collections.Generic.Dictionary<string, object>
            {
                ["to"] = phone,
                ["message"] = message
            };

            if (!string.IsNullOrWhiteSpace(from))
            {
                payload["from"] = from;
            }

            if (!string.IsNullOrWhiteSpace(sender))
            {
                payload["sender"] = sender;
            }

            httpRequest.Content = JsonContent.Create(payload);

            using var response = await _httpClient.SendAsync(httpRequest, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                _logger.LogWarning("SMS dispatch failed: HTTP {StatusCode} - {Body}", response.StatusCode, errorBody);
                return new SmsSendResult(false, null, $"Gateway returned HTTP {response.StatusCode}: {errorBody}");
            }

            _logger.LogInformation("SMS successfully sent to {Phone}", phone);
            return new SmsSendResult(true, $"sms_{Guid.NewGuid():N}", null);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send SMS to {Phone}", phone);
            return new SmsSendResult(false, null, ex.Message);
        }
    }
}
