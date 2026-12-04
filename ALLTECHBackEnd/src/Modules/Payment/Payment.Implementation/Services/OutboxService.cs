using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Payments.Implementation.Services;

public class OutboxService : IOutboxService
{
    private readonly PaymentDbContext _dbContext;
    private readonly IEnvironmentContext _envContext;
    private readonly ILogger<OutboxService> _logger;

    public OutboxService(
        PaymentDbContext dbContext,
        IEnvironmentContext envContext,
        ILogger<OutboxService> logger)
    {
        _dbContext = dbContext;
        _envContext = envContext;
        _logger = logger;
    }

    public async Task<OutboxMessage> EnqueuePaymentEventAsync(
        PaymentIntent intent,
        string eventType,
        string? webhookUrl = null,
        string? signingSecret = null,
        CancellationToken cancellationToken = default)
    {
        if (intent == null)
            throw new ArgumentNullException(nameof(intent));

        var eventId = $"evt_{Guid.NewGuid():N}";
        var resolvedUrl = ResolveTargetUrl(intent, webhookUrl);
        // Without a per-request URL the event goes to the merchant's registered endpoints, each
        // signed with its own secret at send time, so nothing is stored here.
        var resolvedSecret = resolvedUrl is null ? null : ResolveSigningSecret(intent, signingSecret);
        var payloadJson = BuildEventPayload(intent, eventId, eventType);

        var message = new OutboxMessage
        {
            EventId = eventId,
            EventType = eventType,
            MerchantId = intent.MerchantId,
            PaymentIntentId = intent.Id,
            TargetUrl = resolvedUrl ?? string.Empty,
            PayloadJson = payloadJson,
            SigningSecret = resolvedSecret,
            Status = "pending",
            Attempts = 0,
            NextAttemptAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
        MarkSkippedIfNoTarget(message);

        _dbContext.OutboxMessages.Add(message);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Enqueued outbox message {EventId} for {EventType} -> {Url}",
            eventId, eventType, resolvedUrl ?? "registered endpoints");

        return message;
    }

    public async Task<OutboxMessage> EnqueueRefundEventAsync(
        PaymentIntent intent,
        Transaction refund,
        string eventType,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(intent);
        ArgumentNullException.ThrowIfNull(refund);

        var totalRefunded = await _dbContext.Transactions
            .Where(t => t.PaymentIntentId == intent.Id && t.Type == "refund" && t.Status == "succeeded")
            .SumAsync(t => (long?)t.Amount, cancellationToken) ?? 0;

        var eventId = $"evt_{Guid.NewGuid():N}";
        var payload = new
        {
            id = eventId,
            type = eventType,
            createdAt = DateTime.UtcNow.ToString("O"),
            livemode = !IntentSandboxMode.IsSandbox(intent.Metadata),
            data = new
            {
                id = refund.Id,
                paymentId = intent.Id,
                merchantId = intent.MerchantId,
                merchantOrderId = intent.MerchantOrderId,
                amount = refund.Amount,
                currency = intent.Currency,
                status = refund.Status,
                reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
                paymentAmount = intent.Amount,
                paymentStatus = intent.Status,
                totalRefunded,
                refundableRemaining = Math.Max(0, intent.Amount - totalRefunded),
                createdAtUtc = refund.CreatedAtUtc
            }
        };

        // Refunds always go to the merchant's registered endpoints (a refund request has no webhook URL).
        var message = new OutboxMessage
        {
            EventId = eventId,
            EventType = eventType,
            MerchantId = intent.MerchantId,
            PaymentIntentId = intent.Id,
            TargetUrl = string.Empty,
            PayloadJson = JsonSerializer.Serialize(payload),
            Status = "pending",
            Attempts = 0,
            NextAttemptAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
        MarkSkippedIfNoTarget(message);

        _dbContext.OutboxMessages.Add(message);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Enqueued outbox message {EventId} for {EventType} (refund {RefundId})",
            eventId, eventType, refund.Id);

        return message;
    }

    public async Task<OutboxMessage> EnqueuePayoutEventAsync(
        Payout payout,
        string eventType,
        string? webhookUrl = null,
        string? signingSecret = null,
        CancellationToken cancellationToken = default)
    {
        if (payout == null)
            throw new ArgumentNullException(nameof(payout));

        var eventId = $"evt_{Guid.NewGuid():N}";
        var resolvedUrl = !string.IsNullOrWhiteSpace(webhookUrl)
            ? webhookUrl.Trim()
            : ExtractFromMetadata(payout.Metadata, "WebhookUrl", "webhook_url");
        var resolvedSecret = string.IsNullOrWhiteSpace(resolvedUrl)
            ? null
            : !string.IsNullOrWhiteSpace(signingSecret)
                ? signingSecret.Trim()
                : ExtractFromMetadata(payout.Metadata, "WebhookSecret", "webhook_secret");
        var payloadJson = BuildPayoutEventPayload(payout, eventId, eventType);

        var message = new OutboxMessage
        {
            EventId = eventId,
            EventType = eventType,
            MerchantId = payout.MerchantId,
            PaymentIntentId = null,
            TargetUrl = resolvedUrl ?? string.Empty,
            PayloadJson = payloadJson,
            SigningSecret = resolvedSecret,
            Status = "pending",
            Attempts = 0,
            NextAttemptAtUtc = DateTime.UtcNow,
            CorrelationId = Guid.NewGuid().ToString("N")
        };
        MarkSkippedIfNoTarget(message);

        _dbContext.OutboxMessages.Add(message);
        await _dbContext.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Enqueued payout outbox message {EventId} for {EventType} -> {Url}",
            eventId, eventType, resolvedUrl);

        return message;
    }

    public async Task<IReadOnlyList<OutboxMessage>> GetRecentMessagesAsync(
        Guid? merchantId = null,
        string? status = null,
        int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var query = _dbContext.OutboxMessages.AsNoTracking();

        if (merchantId.HasValue && merchantId.Value != Guid.Empty)
            query = query.Where(m => m.MerchantId == merchantId.Value);

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(m => m.Status == status.ToLowerInvariant());

        return await query
            .OrderByDescending(m => m.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 100))
            .ToListAsync(cancellationToken);
    }

    public async Task<OutboxMessage?> RetryMessageAsync(
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var message = await _dbContext.OutboxMessages
            .FirstOrDefaultAsync(m => m.Id == messageId, cancellationToken);

        if (message == null) return null;

        if (string.IsNullOrWhiteSpace(message.TargetUrl) &&
            (!IsForRegisteredEndpoints(message) || message.Status == "fanned_out"))
        {
            // Nothing to send it to, or already handed to each endpoint (retry those deliveries instead).
            return message;
        }

        message.Status = "pending";
        message.NextAttemptAtUtc = DateTime.UtcNow;
        message.UpdatedAtUtc = DateTime.UtcNow;

        await _dbContext.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Scheduled manual retry for outbox message {MessageId}", messageId);

        return message;
    }

    /// <summary>
    /// The merchant's webhook URL for this event, or null when there is none. Never the customer's
    /// ReturnUrl (a browser page, not a webhook receiver) and never a localhost placeholder (nothing
    /// listens there outside a developer's machine).
    /// </summary>
    private static string? ResolveTargetUrl(PaymentIntent intent, string? overrideUrl)
    {
        if (!string.IsNullOrWhiteSpace(overrideUrl))
            return overrideUrl.Trim();

        var metaUrl = ExtractFromMetadata(intent.Metadata, "WebhookUrl", "webhook_url");
        return string.IsNullOrWhiteSpace(metaUrl) ? null : metaUrl.Trim();
    }

    /// <summary>
    /// With no destination the event is still recorded (the outbox doubles as the event history)
    /// but marked "skipped", so the dispatcher never tries to send it.
    /// </summary>
    public static void MarkSkippedIfNoTarget(OutboxMessage message)
    {
        if (!string.IsNullOrWhiteSpace(message.TargetUrl) || IsForRegisteredEndpoints(message))
            return;

        message.TargetUrl = string.Empty;
        message.Status = "skipped";
        message.LastError = "No webhook URL is set for this event, so it was recorded but not sent.";
    }

    /// <summary>
    /// A merchant event with no URL of its own: the dispatcher sends it to every webhook endpoint
    /// the merchant registered for it, in the event's test or live mode.
    /// </summary>
    public static bool IsForRegisteredEndpoints(OutboxMessage message)
        => string.IsNullOrWhiteSpace(message.TargetUrl) &&
           message.WebhookEndpointId is null &&
           message.MerchantId != Guid.Empty &&
           WebhookEndpointRouting.IsMerchantEvent(message.EventType);

    private string? ResolveSigningSecret(PaymentIntent intent, string? overrideSecret)
    {
        if (!string.IsNullOrWhiteSpace(overrideSecret))
            return overrideSecret.Trim();

        var metaSecret = ExtractFromMetadata(intent.Metadata, "WebhookSecret", "webhook_secret");
        if (!string.IsNullOrWhiteSpace(metaSecret))
            return metaSecret.Trim();

        // No secret is known for this intent. Store none rather than a random one: the merchant
        // cannot know a random secret, so its signature could never be verified. The processor marks
        // a message without a secret as failed instead of sending it.
        return null;
    }

    private string BuildEventPayload(PaymentIntent intent, string eventId, string eventType)
    {
        // Mode comes from the intent, not the request: provider callbacks carry no test key.
        var isSandbox = IntentSandboxMode.IsSandbox(intent.Metadata);
        var provider = ExtractFromMetadata(intent.Metadata, "PreferredProvider", "provider") ?? "WALLET";

        var payload = new
        {
            id = eventId,
            type = eventType,
            createdAt = DateTime.UtcNow.ToString("O"),
            livemode = !isSandbox,
            data = new
            {
                id = intent.Id,
                merchantId = intent.MerchantId,
                merchantOrderId = intent.MerchantOrderId,
                amount = intent.Amount,
                amountMinorUnits = intent.Amount,
                currency = intent.Currency,
                status = intent.Status,
                description = intent.Description,
                customerPhone = ExtractFromMetadata(intent.Metadata, "CustomerPhone", "phone"),
                customerEmail = ExtractFromMetadata(intent.Metadata, "CustomerEmail", "email"),
                provider = provider,
                createdAtUtc = intent.CreatedAtUtc
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    private string BuildPayoutEventPayload(Payout payout, string eventId, string eventType)
    {
        var payload = new
        {
            id = eventId,
            type = eventType,
            createdAt = DateTime.UtcNow.ToString("O"),
            // The payout's own mode: payouts run from admin and background contexts with no test key.
            livemode = !(payout.IsSandbox || _envContext.IsSandbox),
            data = new
            {
                id = payout.Id,
                merchantId = payout.MerchantId,
                amount = payout.Amount,
                amountMinorUnits = payout.Amount,
                currency = payout.Currency,
                status = payout.Status,
                destinationType = payout.DestinationType,
                destinationRef = payout.DestinationRef,
                bankFileReference = payout.BankFileReference,
                requiresComplianceHold = payout.RequiresComplianceHold,
                createdAtUtc = payout.CreatedAtUtc
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    private static string? ExtractFromMetadata(string? metadataJson, params string[] propertyNames)
    {
        if (string.IsNullOrWhiteSpace(metadataJson)) return null;

        try
        {
            var node = JsonNode.Parse(metadataJson);
            if (node is not JsonObject obj) return null;

            foreach (var prop in propertyNames)
            {
                if (obj.TryGetPropertyValue(prop, out var val) && val != null)
                    return val.ToString();
            }
        }
        catch
        {
            // Fall through on JSON parse error
        }

        return null;
    }
}
