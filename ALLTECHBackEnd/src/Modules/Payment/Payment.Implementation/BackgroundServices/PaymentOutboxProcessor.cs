using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Security;

namespace AllTech.Payments.Implementation.BackgroundServices;

public class PaymentOutboxProcessor : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan[] RetrySchedule =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(30),
        TimeSpan.FromHours(2),
        TimeSpan.FromHours(6)
    ];

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<PaymentOutboxProcessor> _logger;

    public PaymentOutboxProcessor(
        IServiceScopeFactory scopeFactory,
        IHttpClientFactory httpClientFactory,
        ILogger<PaymentOutboxProcessor> logger)
    {
        _scopeFactory = scopeFactory;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("PaymentOutboxProcessor background service started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessBatchAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error processing outbox messages batch.");
            }

            await Task.Delay(Interval, stoppingToken);
        }
    }

    private async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
        var merchants = scope.ServiceProvider.GetRequiredService<IMerchantApiClient>();

        var messages = await FetchPendingBatchAsync(db, ct);
        if (messages.Count == 0) return;

        foreach (var message in messages)
        {
            await DispatchSingleMessageAsync(db, merchants, message, ct);
        }
    }

    /// <summary>
    /// A message claimed by a dispatcher that never finished it (the process stopped mid-send) is
    /// picked up again after this long. A dispatch takes well under a minute (10 s HTTP timeouts).
    /// </summary>
    public static readonly TimeSpan ClaimTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Claims up to 20 messages that are due. On PostgreSQL one statement selects them with
    /// FOR UPDATE SKIP LOCKED and marks them "processing" before it commits, so when several Payment
    /// API instances run, each message goes to exactly one of them (a plain SELECT … FOR UPDATE
    /// outside a transaction releases its locks immediately and lets two instances send the same
    /// event). Other providers (the in-memory test database) use a plain query.
    /// </summary>
    public static async Task<List<OutboxMessage>> FetchPendingBatchAsync(
        PaymentDbContext db, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        if (db.Database.IsRelational())
        {
            var sql = @"UPDATE payment.""OutboxMessages"" SET ""Status"" = 'processing', ""UpdatedAtUtc"" = {0} " +
                      @"WHERE ""Id"" IN (" +
                      @"SELECT ""Id"" FROM payment.""OutboxMessages"" " +
                      @"WHERE (""Status"" = 'pending' AND ""NextAttemptAtUtc"" <= {0}) " +
                      @"OR (""Status"" = 'processing' AND ""UpdatedAtUtc"" < {1}) " +
                      @"ORDER BY ""NextAttemptAtUtc"" LIMIT 20 FOR UPDATE SKIP LOCKED) " +
                      @"RETURNING *";

            return await db.OutboxMessages.FromSqlRaw(sql, now, now - ClaimTimeout).AsTracking().ToListAsync(ct);
        }

        return await db.OutboxMessages
            .Where(m => m.Status == "pending" && m.NextAttemptAtUtc <= now)
            .OrderBy(m => m.NextAttemptAtUtc)
            .Take(20)
            .ToListAsync(ct);
    }

    public async Task DispatchSingleMessageAsync(
        PaymentDbContext db, IMerchantApiClient merchants, OutboxMessage message, CancellationToken ct)
    {
        message.Status = "processing";
        message.Attempts++;
        await db.SaveChangesAsync(ct);

        if (OutboxService.IsForRegisteredEndpoints(message))
        {
            await FanOutToRegisteredEndpointsAsync(db, merchants, message, ct);
            message.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }

        string targetUrl;
        string secret;
        if (message.WebhookEndpointId is Guid endpointId)
        {
            // A delivery to a registered endpoint: use the endpoint's current URL and secret, so a
            // rotated secret, a paused endpoint or a removed one takes effect immediately.
            var endpoints = await merchants.GetWebhookEndpointsAsync(message.MerchantId, ct);
            if (endpoints is null)
            {
                ApplyBackoff(message, "Could not reach the Merchant service to look up the webhook endpoint");
                message.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }

            var endpoint = endpoints.FirstOrDefault(e => e.Id == endpointId);
            var unusable = endpoint is null ? "The webhook endpoint was removed"
                : !endpoint.IsActive ? "The webhook endpoint is paused or removed"
                : string.IsNullOrWhiteSpace(endpoint.SigningSecret) ? "The webhook endpoint's signing secret was revoked"
                : null;
            if (unusable is not null)
            {
                message.Status = "skipped";
                message.LastError = $"{unusable}, so this event was not sent.";
                message.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }

            targetUrl = endpoint!.Url;
            secret = endpoint.SigningSecret!;
            message.TargetUrl = targetUrl;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(message.TargetUrl))
            {
                // Nothing to send it to; never try.
                OutboxService.MarkSkippedIfNoTarget(message);
                message.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                return;
            }

            if (!HasSigningSecret(message))
            {
                // Never sign with a shared default: anyone who knows a default secret could forge
                // events a merchant would accept. Older messages saved without a secret stop here.
                message.Status = "failed";
                message.LastError = "No signing secret is stored for this message, so it was not sent. Re-send the event once the merchant's webhook endpoint is configured.";
                message.UpdatedAtUtc = DateTime.UtcNow;
                await db.SaveChangesAsync(ct);
                _logger.LogWarning("Outbox message {EventId} has no signing secret; marked failed instead of signing with a default.", message.EventId);
                return;
            }

            targetUrl = message.TargetUrl;
            secret = message.SigningSecret!;
        }

        var attemptedAt = DateTime.UtcNow;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        string? responseSummary;
        try
        {
            var request = CreateSignedRequest(message, targetUrl, secret);
            var client = _httpClientFactory.CreateClient("WebhookDispatcher");
            client.Timeout = TimeSpan.FromSeconds(10);

            using var response = await client.SendAsync(request, ct);
            stopwatch.Stop();
            HandleResponse(message, response);
            responseSummary = await ReadSummaryAsync(response, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            stopwatch.Stop();
            message.ResponseStatusCode = null;
            HandleException(message, ex);
            responseSummary = ex.Message;
        }

        message.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        if (message.WebhookEndpointId is Guid deliveredEndpointId)
        {
            await ReportAttemptAsync(merchants, message, deliveredEndpointId, attemptedAt, stopwatch.ElapsedMilliseconds, responseSummary, ct);
        }
    }

    /// <summary>
    /// Records the attempt in the merchant's delivery history (merchant portal). Best effort: the
    /// delivery itself already happened, so a failed report is logged, never retried into a resend.
    /// </summary>
    private async Task ReportAttemptAsync(
        IMerchantApiClient merchants, OutboxMessage message, Guid endpointId, DateTime attemptedAt,
        long durationMs, string? responseSummary, CancellationToken ct)
    {
        var report = new WebhookDeliveryReportDto(
            message.Id,
            message.MerchantId,
            endpointId,
            WebhookEndpointRouting.RootEventId(message.EventId),
            message.EventType,
            message.PayloadJson,
            message.Attempts,
            IsSuccess: message.Status == "delivered",
            WillRetry: message.Status == "pending",
            message.ResponseStatusCode,
            responseSummary,
            durationMs,
            attemptedAt,
            message.Status == "pending" ? message.NextAttemptAtUtc : null);

        if (!await merchants.ReportWebhookDeliveryAsync(report, ct))
        {
            _logger.LogWarning("Delivery attempt {Attempt} of {EventId} was not recorded in the merchant's delivery history.",
                message.Attempts, message.EventId);
        }
    }

    private static async Task<string?> ReadSummaryAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            var summary = $"HTTP {(int)response.StatusCode}{(string.IsNullOrWhiteSpace(body) ? string.Empty : ": " + body.Trim())}";
            return summary.Length > 300 ? summary[..300] : summary;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"HTTP {(int)response.StatusCode}";
        }
    }

    /// <summary>
    /// Queues one delivery per registered endpoint that should receive the event. The event itself
    /// stays as the record ("fanned_out"); deliveries carry the endpoint id, never the secret.
    /// </summary>
    private async Task FanOutToRegisteredEndpointsAsync(
        PaymentDbContext db, IMerchantApiClient merchants, OutboxMessage message, CancellationToken ct)
    {
        var endpoints = await merchants.GetWebhookEndpointsAsync(message.MerchantId, ct);
        if (endpoints is null)
        {
            ApplyBackoff(message, "Could not reach the Merchant service to look up webhook endpoints");
            return;
        }

        var isSandbox = WebhookEndpointRouting.IsSandboAllTechload(message.PayloadJson);
        var targets = endpoints
            .Where(e => WebhookEndpointRouting.Receives(e, message.EventType, isSandbox))
            .ToList();

        if (targets.Count == 0)
        {
            message.Status = "skipped";
            message.LastError = $"No active {(isSandbox ? "test" : "live")} webhook endpoint is registered for {message.EventType}, so it was recorded but not sent.";
            return;
        }

        // A re-run (manual retry of a skipped event) must not queue a second delivery to the same endpoint.
        var deliveryIds = targets.Select(e => WebhookEndpointRouting.DeliveryEventId(message.EventId, e.Id)).ToList();
        var existing = await db.OutboxMessages
            .Where(m => deliveryIds.Contains(m.EventId))
            .Select(m => m.EventId)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        foreach (var endpoint in targets)
        {
            var deliveryId = WebhookEndpointRouting.DeliveryEventId(message.EventId, endpoint.Id);
            if (existing.Contains(deliveryId))
            {
                continue;
            }

            db.OutboxMessages.Add(new OutboxMessage
            {
                EventId = deliveryId,
                EventType = message.EventType,
                MerchantId = message.MerchantId,
                PaymentIntentId = message.PaymentIntentId,
                TargetUrl = endpoint.Url,
                PayloadJson = message.PayloadJson,
                WebhookEndpointId = endpoint.Id,
                Status = "pending",
                Attempts = 0,
                NextAttemptAtUtc = now,
                CorrelationId = message.CorrelationId
            });
        }

        message.Status = "fanned_out";
        message.ProcessedAtUtc = now;
        message.LastError = null;
        _logger.LogInformation("Outbox event {EventId} ({EventType}) queued for {Count} registered endpoint(s).",
            message.EventId, message.EventType, targets.Count);
    }

    /// <summary>A message with its own URL is only ever signed with its own stored secret.</summary>
    public static bool HasSigningSecret(OutboxMessage message) => !string.IsNullOrWhiteSpace(message.SigningSecret);

    private static HttpRequestMessage CreateSignedRequest(OutboxMessage message, string targetUrl, string secret)
    {
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = WebhookSecurity.ComputeSignature(message.PayloadJson, secret, timestamp);
        var signatureHeader = WebhookSecurity.FormatSignatureHeader(timestamp, signature);

        var request = new HttpRequestMessage(HttpMethod.Post, targetUrl)
        {
            Content = new StringContent(message.PayloadJson, Encoding.UTF8, "application/json")
        };

        request.Headers.Add(WebhookSecurity.HeaderSignature, signatureHeader);
        // Same id for every endpoint and every retry, so the merchant can de-duplicate.
        request.Headers.Add("X-Event-Id", WebhookEndpointRouting.RootEventId(message.EventId));
        request.Headers.Add("X-Event-Type", message.EventType);
        request.Headers.Add("X-Correlation-ID", message.CorrelationId ?? Guid.NewGuid().ToString("N"));

        return request;
    }

    private void HandleResponse(OutboxMessage message, HttpResponseMessage response)
    {
        message.ResponseStatusCode = (int)response.StatusCode;

        if (response.IsSuccessStatusCode)
        {
            message.Status = "delivered";
            message.ProcessedAtUtc = DateTime.UtcNow;
            message.LastError = null;
            _logger.LogInformation("Outbox message {EventId} delivered successfully to {Url}.",
                message.EventId, message.TargetUrl);
            return;
        }

        if ((int)response.StatusCode is >= 400 and < 500)
        {
            message.Status = "dead";
            message.LastError = $"Client error: {(int)response.StatusCode}";
            _logger.LogWarning("Outbox message {EventId} permanently failed with client error {Status}.",
                message.EventId, response.StatusCode);
            return;
        }

        ApplyBackoff(message, $"HTTP {(int)response.StatusCode}");
    }

    private void HandleException(OutboxMessage message, Exception ex)
    {
        _logger.LogWarning(ex, "Failed to deliver outbox message {EventId} to {Url}.",
            message.EventId, message.TargetUrl);
        ApplyBackoff(message, ex.Message);
    }

    private void ApplyBackoff(OutboxMessage message, string reason)
    {
        if (message.Attempts <= RetrySchedule.Length)
        {
            var delay = RetrySchedule[message.Attempts - 1];
            message.Status = "pending";
            message.NextAttemptAtUtc = DateTime.UtcNow + delay;
            message.LastError = $"{reason}. Retrying in {delay.TotalMinutes:F1}m (attempt {message.Attempts}).";
        }
        else
        {
            message.Status = "failed";
            message.LastError = $"{reason}. Max retries exceeded ({message.Attempts}).";
        }
    }
}
