using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Implementation.Developer.Constants;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Merchants.Infrastructure.Enums;
using AllTech.Merchants.Infrastructure.Enums.Developers;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
using DeveloperEntity = AllTech.Merchants.Infrastructure.Models.Developers.Developer;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Merchants.Implementation.Developer.Services;

public sealed class WebhookService(
    MerchantDbContext dbContext,
    IEnvironmentContext envContext,
    IHttpClientFactory httpClientFactory,
    WebhookSecretCipher secretCipher) : IWebhookService
{
    private readonly IHttpClientFactory _httpClientFactory = httpClientFactory;

    public async Task<IReadOnlyList<MerchantWebhookEndpointDto>> GetMerchantEndpointsAsync(
        Guid userId,
        string? environment = null,
        CancellationToken ct = default)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var isSandbox = envContext.IsSandbox ||
                        string.Equals(environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(environment, "Sandbox", StringComparison.OrdinalIgnoreCase);

        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, isSandbox, ct);
        var envDisplay = isSandbox ? "Test" : "Live";

        var endpoints = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .Where(e => e.ApplicationId == app.Id)
            .OrderByDescending(e => e.CreatedAtUtc)
            .ToListAsync(ct);

        var endpointIds = endpoints.Select(e => e.Id).ToList();

        var subscriptions = await dbContext.WebhookSubscriptions
            .AsNoTracking()
            .Where(s => endpointIds.Contains(s.WebhookEndpointId) && s.IsActive)
            .ToListAsync(ct);

        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;
        var result = new List<MerchantWebhookEndpointDto>();

        foreach (var ep in endpoints)
        {
            var eventTypes = subscriptions
                .Where(s => s.WebhookEndpointId == ep.Id)
                .Select(s => EventCatalog.ToEventCode(s.EventType))
                .Distinct()
                .ToList();

            if (eventTypes.Count == 0)
            {
                eventTypes.Add(EventCatalog.PaymentSucceeded);
                eventTypes.Add(EventCatalog.PaymentFailed);
            }

            // CRITICAL: Plaintext signing secrets are NEVER exposed in GET listings (Show-Once Policy)
            result.Add(new MerchantWebhookEndpointDto(
                ep.Id,
                ep.ApplicationId,
                ep.Url,
                envDisplay,
                $"{prefix}••••••••••••••••••••••••••••••••",
                null,
                eventTypes,
                ep.IsActive ? "ACTIVE" : "INACTIVE",
                ep.Description,
                ep.CreatedAtUtc
            ));
        }

        return result;
    }

    public async Task<MerchantWebhookEndpointDto> CreateMerchantEndpointAsync(
        Guid userId,
        CreateMerchantWebhookRequest request,
        CancellationToken ct = default)
    {
        await ValidateWebhookUrlAsync(request.Url);

        var merchant = await GetMerchantForUserAsync(userId, ct);
        var isSandbox = envContext.IsSandbox ||
                        string.Equals(request.Environment, "Test", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(request.Environment, "Sandbox", StringComparison.OrdinalIgnoreCase);

        var app = await GetOrCreateDefaultAppForMerchantAsync(merchant, isSandbox, ct);
        var trimmedUrl = request.Url.Trim();

        var rawSecret = WebhookSecurity.GenerateSigningSecret(isSandbox);
        var hash = ApiKeySecurity.HashKey(rawSecret);
        var encrypted = EncryptSecret(rawSecret);

        var endpoint = new WebhookEndpoint
        {
            ApplicationId = app.Id,
            Url = trimmedUrl,
            SecretHash = $"{hash}|{encrypted}",
            Description = request.Description ?? $"Webhook for {merchant.TradingName ?? merchant.Name} ({(isSandbox ? "Sandbox" : "Live")})",
            IsActive = true
        };

        dbContext.WebhookEndpoints.Add(endpoint);

        var eventNames = request.EventTypes?.Where(e => !string.IsNullOrWhiteSpace(e)).ToList() ?? [];
        if (eventNames.Count == 0)
        {
            eventNames.Add(EventCatalog.PaymentSucceeded);
            eventNames.Add(EventCatalog.PaymentFailed);
        }

        foreach (var evtName in eventNames)
        {
            if (!EventCatalog.IsValid(evtName))
            {
                throw new DomainException(400, "webhook.invalid_event", $"Event type '{evtName}' is not supported by AllTech EventCatalog.");
            }
        }

        var createdEventNames = new List<string>();
        foreach (var evtName in eventNames)
        {
            if (EventCatalog.TryMapToEnum(evtName, out var eventType))
            {
                dbContext.WebhookSubscriptions.Add(new WebhookSubscription
                {
                    WebhookEndpointId = endpoint.Id,
                    EventType = eventType,
                    IsActive = true
                });
                createdEventNames.Add(EventCatalog.ToEventCode(eventType));
            }
        }

        await dbContext.SaveChangesAsync(ct);

        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;

        return new MerchantWebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            isSandbox ? "Test" : "Live",
            $"{prefix}••••••••••••••••••••••••••••••••",
            rawSecret, // Plaintext revealed strictly once upon creation
            createdEventNames.Count > 0 ? createdEventNames : eventNames,
            "ACTIVE",
            endpoint.Description,
            endpoint.CreatedAtUtc
        );
    }

    public async Task<MerchantWebhookEndpointDto> UpdateMerchantEndpointAsync(
        Guid userId,
        Guid endpointId,
        UpdateMerchantWebhookRequest request,
        CancellationToken ct = default)
    {
        await ValidateWebhookUrlAsync(request.Url);

        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        endpoint.Url = request.Url.Trim();
        endpoint.Description = request.Description;
        endpoint.UpdatedAtUtc = DateTime.UtcNow;

        var existingSubscriptions = await dbContext.WebhookSubscriptions
            .Where(s => s.WebhookEndpointId == endpoint.Id)
            .ToListAsync(ct);

        var eventNames = request.EventTypes?.Where(e => !string.IsNullOrWhiteSpace(e)).ToList() ?? [];
        if (eventNames.Count == 0)
        {
            eventNames.Add(EventCatalog.PaymentSucceeded);
            eventNames.Add(EventCatalog.PaymentFailed);
        }

        foreach (var evtName in eventNames)
        {
            if (!EventCatalog.IsValid(evtName))
            {
                throw new DomainException(400, "webhook.invalid_event", $"Event type '{evtName}' is not supported by AllTech EventCatalog.");
            }
        }

        foreach (var sub in existingSubscriptions)
        {
            sub.IsActive = false;
        }

        var updatedEventNames = new List<string>();
        foreach (var evtName in eventNames)
        {
            if (EventCatalog.TryMapToEnum(evtName, out var eventType))
            {
                var existing = existingSubscriptions.FirstOrDefault(s => s.EventType == eventType);
                if (existing != null)
                {
                    existing.IsActive = true;
                }
                else
                {
                    dbContext.WebhookSubscriptions.Add(new WebhookSubscription
                    {
                        WebhookEndpointId = endpoint.Id,
                        EventType = eventType,
                        IsActive = true
                    });
                }
                updatedEventNames.Add(EventCatalog.ToEventCode(eventType));
            }
        }

        await dbContext.SaveChangesAsync(ct);

        var app = await dbContext.Applications.FirstOrDefaultAsync(a => a.Id == endpoint.ApplicationId, ct);
        var isSandbox = app?.Environment == AppEnvironment.Development;
        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;

        return new MerchantWebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            isSandbox ? "Test" : "Live",
            $"{prefix}••••••••••••••••••••••••••••••••",
            null, // Plaintext secret is not returned on update
            updatedEventNames.Count > 0 ? updatedEventNames : eventNames,
            endpoint.IsActive ? "ACTIVE" : "INACTIVE",
            endpoint.Description,
            endpoint.CreatedAtUtc
        );
    }

    public async Task<MerchantWebhookEndpointDto> ToggleMerchantEndpointStatusAsync(
        Guid userId,
        Guid endpointId,
        ToggleWebhookEndpointStatusRequest request,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        endpoint.IsActive = request.IsActive;
        endpoint.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(ct);

        var subscriptions = await dbContext.WebhookSubscriptions
            .AsNoTracking()
            .Where(s => s.WebhookEndpointId == endpoint.Id && s.IsActive)
            .Select(s => s.EventType.ToString())
            .ToListAsync(ct);

        var app = await dbContext.Applications.FirstOrDefaultAsync(a => a.Id == endpoint.ApplicationId, ct);
        var isSandbox = app?.Environment == AppEnvironment.Development;
        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;

        return new MerchantWebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            isSandbox ? "Test" : "Live",
            $"{prefix}••••••••••••••••••••••••••••••••",
            null,
            subscriptions,
            endpoint.IsActive ? "ACTIVE" : "INACTIVE",
            endpoint.Description,
            endpoint.CreatedAtUtc
        );
    }

    public async Task<MerchantWebhookEndpointDto> RotateMerchantEndpointSecretAsync(
        Guid userId,
        Guid endpointId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId) && e.IsActive, ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found or inactive.");
        }

        var app = await dbContext.Applications.FirstOrDefaultAsync(a => a.Id == endpoint.ApplicationId, ct);
        var isSandbox = app?.Environment == AppEnvironment.Development;
        var newRawSecret = WebhookSecurity.GenerateSigningSecret(isSandbox);
        var newHash = ApiKeySecurity.HashKey(newRawSecret);
        var newEncrypted = EncryptSecret(newRawSecret);

        endpoint.SecretHash = $"{newHash}|{newEncrypted}";
        endpoint.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(ct);

        var subscriptions = await dbContext.WebhookSubscriptions
            .AsNoTracking()
            .Where(s => s.WebhookEndpointId == endpoint.Id && s.IsActive)
            .Select(s => s.EventType.ToString())
            .ToListAsync(ct);

        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;

        return new MerchantWebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            isSandbox ? "Test" : "Live",
            $"{prefix}••••••••••••••••••••••••••••••••",
            newRawSecret, // Plaintext revealed upon rotation
            subscriptions,
            "ACTIVE",
            endpoint.Description,
            endpoint.CreatedAtUtc
        );
    }

    public async Task<bool> RevokeMerchantEndpointSecretAsync(
        Guid userId,
        Guid endpointId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        // Invalidate the secret immediately and deactivate deliveries
        endpoint.IsActive = false;
        endpoint.SecretHash = "REVOKED";
        endpoint.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(ct);
        return true;
    }

    public async Task<bool> DeleteMerchantEndpointAsync(
        Guid userId,
        Guid endpointId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        endpoint.IsActive = false;
        endpoint.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync(ct);
        return true;
    }

    public async Task<MerchantWebhookEndpointDto> UpdateSubscriptionsAsync(
        Guid userId,
        Guid endpointId,
        UpdateWebhookSubscriptionsRequest request,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);
        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        var eventNames = request.EventTypes?.Where(e => !string.IsNullOrWhiteSpace(e)).ToList() ?? [];
        if (eventNames.Count == 0)
        {
            throw new DomainException(400, "webhook.subscriptions_required", "At least one event subscription must be selected.");
        }

        foreach (var evtName in eventNames)
        {
            if (!EventCatalog.IsValid(evtName))
            {
                throw new DomainException(400, "webhook.invalid_event", $"Event type '{evtName}' is not supported by AllTech EventCatalog.");
            }
        }

        var existingSubscriptions = await dbContext.WebhookSubscriptions
            .Where(s => s.WebhookEndpointId == endpoint.Id)
            .ToListAsync(ct);

        foreach (var sub in existingSubscriptions)
        {
            sub.IsActive = false;
        }

        var updatedEventNames = new List<string>();
        foreach (var evtName in eventNames)
        {
            if (EventCatalog.TryMapToEnum(evtName, out var eventType))
            {
                var existing = existingSubscriptions.FirstOrDefault(s => s.EventType == eventType);
                if (existing != null)
                {
                    existing.IsActive = true;
                }
                else
                {
                    dbContext.WebhookSubscriptions.Add(new WebhookSubscription
                    {
                        WebhookEndpointId = endpoint.Id,
                        EventType = eventType,
                        IsActive = true
                    });
                }
                updatedEventNames.Add(EventCatalog.ToEventCode(eventType));
            }
        }

        endpoint.UpdatedAtUtc = DateTime.UtcNow;
        await dbContext.SaveChangesAsync(ct);

        var app = await dbContext.Applications.FirstOrDefaultAsync(a => a.Id == endpoint.ApplicationId, ct);
        var isSandbox = app?.Environment == AppEnvironment.Development;
        var prefix = isSandbox ? WebhookSecurity.SecretTestPrefix : WebhookSecurity.SecretLivePrefix;

        return new MerchantWebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            isSandbox ? "Test" : "Live",
            $"{prefix}••••••••••••••••••••••••••••••••",
            null,
            updatedEventNames.Distinct().ToList(),
            endpoint.IsActive ? "ACTIVE" : "INACTIVE",
            endpoint.Description,
            endpoint.CreatedAtUtc
        );
    }

    /// <summary>
    /// The events merchants can subscribe to, with samples in exactly the shape AllTech sends
    /// (Payment module OutboxService). Amounts are in minor units (santim).
    /// </summary>
    public Task<IReadOnlyList<WebhookEventInfoDto>> GetSupportedEventsAsync(CancellationToken ct = default)
    {
        IReadOnlyList<WebhookEventInfoDto> events =
        [
            new WebhookEventInfoDto(
                Code: EventCatalog.PaymentSucceeded,
                Name: "Payment Succeeded",
                Category: "Payment",
                Description: "Sent when the customer has paid and the provider confirmed it.",
                SamplePayloadJson: """
                {
                  "id": "evt_3fa85f64c0a14b7e9d1c2b3a4f5e6d70",
                  "type": "payment.succeeded",
                  "createdAt": "2026-10-27T08:30:00.0000000Z",
                  "livemode": false,
                  "data": {
                    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    "merchantId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
                    "merchantOrderId": "ORD-2026-001",
                    "amount": 250000,
                    "amountMinorUnits": 250000,
                    "currency": "ETB",
                    "status": "succeeded",
                    "description": "Order ORD-2026-001",
                    "customerPhone": "+251911223344",
                    "customerEmail": null,
                    "provider": "TELEBIRR",
                    "createdAtUtc": "2026-10-27T08:25:00Z"
                  }
                }
                """
            ),
            new WebhookEventInfoDto(
                Code: EventCatalog.PaymentFailed,
                Name: "Payment Failed",
                Category: "Payment",
                Description: "Sent when the payment failed, for example because the provider declined it.",
                SamplePayloadJson: """
                {
                  "id": "evt_4bb96e75d1b24c8fae2d3c4b5a6f7e81",
                  "type": "payment.failed",
                  "createdAt": "2026-10-27T08:30:00.0000000Z",
                  "livemode": false,
                  "data": {
                    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    "merchantId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
                    "merchantOrderId": "ORD-2026-001",
                    "amount": 250000,
                    "amountMinorUnits": 250000,
                    "currency": "ETB",
                    "status": "failed",
                    "description": "Order ORD-2026-001",
                    "customerPhone": "+251911223344",
                    "customerEmail": null,
                    "provider": "TELEBIRR",
                    "createdAtUtc": "2026-10-27T08:25:00Z"
                  }
                }
                """
            ),
            new WebhookEventInfoDto(
                Code: EventCatalog.PaymentExpired,
                Name: "Payment Expired",
                Category: "Payment",
                Description: "Sent when the customer never completed the payment and it can no longer be paid.",
                SamplePayloadJson: """
                {
                  "id": "evt_5aa07f86e2c34d9fbf3e4d5c6b7a8f92",
                  "type": "payment.expired",
                  "createdAt": "2026-10-27T08:30:00.0000000Z",
                  "livemode": false,
                  "data": {
                    "id": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    "merchantId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
                    "merchantOrderId": "ORD-2026-001",
                    "amount": 250000,
                    "amountMinorUnits": 250000,
                    "currency": "ETB",
                    "status": "expired",
                    "description": "Order ORD-2026-001",
                    "customerPhone": "+251911223344",
                    "customerEmail": null,
                    "provider": "TELEBIRR",
                    "createdAtUtc": "2026-10-27T08:25:00Z"
                  }
                }
                """
            ),
            new WebhookEventInfoDto(
                Code: EventCatalog.RefundCompleted,
                Name: "Refund Completed",
                Category: "Refund",
                Description: "Sent when a refund has been processed. Includes the payment's new status and refund totals.",
                SamplePayloadJson: """
                {
                  "id": "evt_5cc07f86e2c34e0a8f4e5d6c7b8a9fa3",
                  "type": "refund.completed",
                  "createdAt": "2026-10-27T08:35:00.0000000Z",
                  "livemode": false,
                  "data": {
                    "id": "9b2f4c1e-8d3a-4e5f-a6b7-c8d9e0f1a2b3",
                    "paymentId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
                    "merchantId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
                    "merchantOrderId": "ORD-2026-001",
                    "amount": 50000,
                    "currency": "ETB",
                    "status": "succeeded",
                    "reason": "Customer cancellation",
                    "paymentAmount": 250000,
                    "paymentStatus": "partially_refunded",
                    "totalRefunded": 50000,
                    "refundableRemaining": 200000,
                    "createdAtUtc": "2026-10-27T08:35:00Z"
                  }
                }
                """
            ),
            new WebhookEventInfoDto(
                Code: EventCatalog.SettlementPaid,
                Name: "Settlement Paid",
                Category: "Settlement",
                Description: "Sent when a payout of your balance has been paid to your bank account.",
                SamplePayloadJson: """
                {
                  "id": "evt_6dd18a97f3d45f1b9a5f6e7d8c9b0ab4",
                  "type": "settlement.paid",
                  "createdAt": "2026-10-27T09:00:00.0000000Z",
                  "livemode": false,
                  "data": {
                    "id": "1e2d3c4b-5a69-4788-97a6-b5c4d3e2f1a0",
                    "merchantId": "7c9e6679-7425-40de-944b-e07fc1f90ae7",
                    "amount": 1250000,
                    "amountMinorUnits": 1250000,
                    "currency": "ETB",
                    "status": "paid",
                    "destinationType": "bank_account",
                    "destinationRef": "1000123451234",
                    "bankFileReference": "PO-ET-992144",
                    "requiresComplianceHold": false,
                    "createdAtUtc": "2026-10-27T08:00:00Z"
                  }
                }
                """
            )
        ];

        return Task.FromResult(events);
    }

    public async Task<WebhookTestPingResponse> SendTestPingAsync(
        Guid userId,
        Guid endpointId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == endpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint == null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        if (!endpoint.IsActive)
        {
            throw new DomainException(400, "webhook.endpoint_inactive", "Cannot ping a disabled or deactivated webhook endpoint. Please enable the endpoint first.");
        }

        await ValidateWebhookUrlAsync(endpoint.Url);

        var app = await dbContext.Applications.FirstOrDefaultAsync(a => a.Id == endpoint.ApplicationId, ct);
        var isSandbox = app?.Environment == AppEnvironment.Development;

        string rawSecret;
        if (endpoint.SecretHash.Contains('|'))
        {
            var parts = endpoint.SecretHash.Split('|');
            rawSecret = DecryptSecret(parts[1]) ?? WebhookSecurity.GenerateSigningSecret(isSandbox);
        }
        else
        {
            rawSecret = WebhookSecurity.GenerateSigningSecret(isSandbox);
        }

        var pingEventId = $"evt_ping_{Guid.NewGuid():N}";
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var payloadObj = new
        {
            id = pingEventId,
            livemode = !isSandbox,
            type = "ping.verified",
            createdAt = DateTime.UtcNow.ToString("O"),
            data = new
            {
                message = "This is a real-time signed test webhook event from the AllTech Merchant Portal.",
                merchantId = merchant.Id,
                merchantName = merchant.TradingName ?? merchant.Name,
                applicationId = endpoint.ApplicationId,
                endpointUrl = endpoint.Url
            }
        };

        var rawJson = JsonSerializer.Serialize(payloadObj);
        var signature = WebhookSecurity.ComputeSignature(rawJson, rawSecret, timestamp);
        var signatureHeader = WebhookSecurity.FormatSignatureHeader(timestamp, signature);

        var delivery = new WebhookDelivery
        {
            WebhookEndpointId = endpoint.Id,
            EventType = WebhookEventType.PaymentSucceeded,
            CorrelationId = pingEventId,
            PayloadJson = rawJson,
            Status = WebhookDeliveryStatus.Queued,
            AttemptCount = 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        dbContext.WebhookDeliveries.Add(delivery);

        var stopwatch = Stopwatch.StartNew();
        int? statusCode = null;
        string? responseSnippet = null;
        bool isSuccess = false;

        try
        {
            // SSRF protection: the guarded client re-checks the resolved address on every connection
            // (registration-time checks can be bypassed by re-pointing DNS) and never follows redirects.
            using var client = _httpClientFactory.CreateClient(OutboundUrlGuard.ClientName);
            client.Timeout = TimeSpan.FromSeconds(6);

            using var message = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
            {
                Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
            };
            message.Headers.Add(WebhookSecurity.HeaderSignature, signatureHeader);
            message.Headers.Add("User-Agent", "AllTech-Webhook-Dispatcher/2.0");

            var response = await client.SendAsync(message, ct);
            stopwatch.Stop();

            statusCode = (int)response.StatusCode;
            isSuccess = response.IsSuccessStatusCode;
            responseSnippet = await response.Content.ReadAsStringAsync(ct);
            if (responseSnippet.Length > 200) responseSnippet = responseSnippet[..200];

            delivery.Status = isSuccess ? WebhookDeliveryStatus.Succeeded : WebhookDeliveryStatus.Failed;
            delivery.CompletedAtUtc = DateTime.UtcNow;

            var attempt = new WebhookDeliveryAttempt
            {
                WebhookDeliveryId = delivery.Id,
                AttemptNumber = 1,
                IsSuccess = isSuccess,
                ResponseStatusCode = statusCode,
                ResponseBodySummary = responseSnippet,
                DurationMs = stopwatch.ElapsedMilliseconds,
                AttemptedAtUtc = DateTime.UtcNow
            };
            dbContext.WebhookDeliveryAttempts.Add(attempt);
            await dbContext.SaveChangesAsync(ct);

            return new WebhookTestPingResponse(
                isSuccess,
                statusCode,
                isSuccess 
                    ? $"Target endpoint '{endpoint.Url}' received and verified the webhook successfully!" 
                    : $"The target server at '{endpoint.Url}' responded with HTTP {statusCode}: {responseSnippet}. Note: Webhook URLs must point to a backend API that accepts POST requests, not the frontend portal page.",
                stopwatch.ElapsedMilliseconds
            );
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            delivery.Status = WebhookDeliveryStatus.Failed;
            delivery.CompletedAtUtc = DateTime.UtcNow;

            var attempt = new WebhookDeliveryAttempt
            {
                WebhookDeliveryId = delivery.Id,
                AttemptNumber = 1,
                IsSuccess = false,
                ResponseStatusCode = null,
                ResponseBodySummary = ex.Message,
                DurationMs = stopwatch.ElapsedMilliseconds,
                AttemptedAtUtc = DateTime.UtcNow
            };
            dbContext.WebhookDeliveryAttempts.Add(attempt);
            await dbContext.SaveChangesAsync(ct);

            return new WebhookTestPingResponse(
                false,
                null,
                $"Failed to reach endpoint: {ex.Message}",
                stopwatch.ElapsedMilliseconds
            );
        }
    }

    public async Task<IReadOnlyList<WebhookEndpointDto>> ListEndpointsAsync(Guid developerId, CancellationToken ct = default)
    {
        var endpoints = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .Where(x => x.ApplicationId == developerId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .ToListAsync(ct);

        return endpoints.Select(e => new WebhookEndpointDto(
            e.Id,
            e.ApplicationId,
            e.Url,
            e.SecretHash,
            e.IsActive ? "Active" : "Inactive",
            e.CreatedAtUtc
        )).ToList();
    }

    public async Task<WebhookEndpointDto> GetEndpointAsync(Guid id, CancellationToken ct = default)
    {
        var endpoint = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (endpoint is null)
        {
            throw new DomainException(404, "webhook.not_found", "Webhook endpoint not found.");
        }

        return new WebhookEndpointDto(
            endpoint.Id,
            endpoint.ApplicationId,
            endpoint.Url,
            endpoint.SecretHash,
            endpoint.IsActive ? "Active" : "Inactive",
            endpoint.CreatedAtUtc
        );
    }

    public async Task<WebhookEndpointDto> CreateEndpointAsync(WebhookEndpointDto endpointDto, CancellationToken ct = default)
    {
        await ValidateWebhookUrlAsync(endpointDto.Url);

        var rawSigningSecret = WebhookSecurity.GenerateSigningSecret(envContext.IsSandbox);
        var secretHash = ApiKeySecurity.HashKey(rawSigningSecret);
        var encrypted = EncryptSecret(rawSigningSecret);

        var entity = new WebhookEndpoint
        {
            ApplicationId = endpointDto.DeveloperId,
            Url = endpointDto.Url,
            SecretHash = $"{secretHash}|{encrypted}",
            Description = $"Webhook endpoint for {(envContext.IsSandbox ? "Sandbox" : "Production")}",
            IsActive = true
        };

        dbContext.WebhookEndpoints.Add(entity);
        await dbContext.SaveChangesAsync(ct);

        return new WebhookEndpointDto(
            entity.Id,
            entity.ApplicationId,
            entity.Url,
            rawSigningSecret, // Revealed once on creation
            "Active",
            entity.CreatedAtUtc
        );
    }

    public async Task<IReadOnlyList<MerchantWebhookDeliveryDto>> GetMerchantDeliveriesAsync(
        Guid userId,
        Guid? endpointId = null,
        string? status = null,
        DateTime? fromUtc = null,
        DateTime? toUtc = null,
        int limit = 50,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var endpointsQuery = dbContext.WebhookEndpoints
            .AsNoTracking()
            .Where(e => appIds.Contains(e.ApplicationId));

        if (endpointId.HasValue && endpointId.Value != Guid.Empty)
        {
            endpointsQuery = endpointsQuery.Where(e => e.Id == endpointId.Value);
        }

        var endpoints = await endpointsQuery.ToListAsync(ct);
        var merchantEndpointIds = endpoints.Select(e => e.Id).ToList();
        var endpointMap = endpoints.ToDictionary(e => e.Id, e => e.Url);

        if (merchantEndpointIds.Count == 0)
        {
            return [];
        }

        var query = dbContext.WebhookDeliveries
            .AsNoTracking()
            .Where(d => merchantEndpointIds.Contains(d.WebhookEndpointId));

        if (!string.IsNullOrWhiteSpace(status) && !string.Equals(status, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<WebhookDeliveryStatus>(status, true, out var parsedStatus))
            {
                query = query.Where(d => d.Status == parsedStatus);
            }
        }

        if (fromUtc.HasValue)
        {
            query = query.Where(d => d.CreatedAtUtc >= fromUtc.Value);
        }

        if (toUtc.HasValue)
        {
            query = query.Where(d => d.CreatedAtUtc <= toUtc.Value);
        }

        var deliveries = await query
            .OrderByDescending(d => d.CreatedAtUtc)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync(ct);

        var deliveryIds = deliveries.Select(d => d.Id).ToList();
        var attempts = await dbContext.WebhookDeliveryAttempts
            .AsNoTracking()
            .Where(a => deliveryIds.Contains(a.WebhookDeliveryId))
            .OrderByDescending(a => a.AttemptedAtUtc)
            .ToListAsync(ct);

        var attemptsGrouped = attempts.GroupBy(a => a.WebhookDeliveryId).ToDictionary(g => g.Key, g => g.ToList());

        return deliveries.Select(d =>
        {
            endpointMap.TryGetValue(d.WebhookEndpointId, out var url);
            attemptsGrouped.TryGetValue(d.Id, out var devAttempts);
            var latestAttempt = devAttempts?.FirstOrDefault();

            return new MerchantWebhookDeliveryDto(
                d.Id,
                d.WebhookEndpointId,
                url ?? "Unknown Endpoint",
                EventCatalog.ToEventCode(d.EventType),
                d.Status.ToString(),
                d.AttemptCount,
                latestAttempt?.ResponseStatusCode,
                latestAttempt?.DurationMs,
                WebhookSecurity.MaskSensitivePayload(d.PayloadJson),
                latestAttempt?.ResponseBodySummary,
                d.CreatedAtUtc,
                d.CompletedAtUtc,
                devAttempts?.Select(a => new WebhookDeliveryAttemptDto(
                    a.Id,
                    a.AttemptNumber,
                    a.IsSuccess,
                    a.ResponseStatusCode,
                    a.ResponseBodySummary,
                    a.DurationMs,
                    a.AttemptedAtUtc
                )).ToList()
            );
        }).ToList();
    }

    public async Task<MerchantWebhookDeliveryDto> GetMerchantDeliveryDetailAsync(
        Guid userId,
        Guid deliveryId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var delivery = await dbContext.WebhookDeliveries
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deliveryId, ct);

        if (delivery is null)
        {
            throw new DomainException(404, "webhook.delivery_not_found", "Webhook delivery record not found.");
        }

        var endpoint = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == delivery.WebhookEndpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint is null)
        {
            throw new DomainException(403, "webhook.access_denied", "You do not have permission to view this delivery record.");
        }

        var attempts = await dbContext.WebhookDeliveryAttempts
            .AsNoTracking()
            .Where(a => a.WebhookDeliveryId == delivery.Id)
            .OrderBy(a => a.AttemptNumber)
            .ToListAsync(ct);

        var latestAttempt = attempts.LastOrDefault();

        return new MerchantWebhookDeliveryDto(
            delivery.Id,
            delivery.WebhookEndpointId,
            endpoint.Url,
            EventCatalog.ToEventCode(delivery.EventType),
            delivery.Status.ToString(),
            delivery.AttemptCount,
            latestAttempt?.ResponseStatusCode,
            latestAttempt?.DurationMs,
            WebhookSecurity.MaskSensitivePayload(delivery.PayloadJson),
            latestAttempt?.ResponseBodySummary,
            delivery.CreatedAtUtc,
            delivery.CompletedAtUtc,
            attempts.Select(a => new WebhookDeliveryAttemptDto(
                a.Id,
                a.AttemptNumber,
                a.IsSuccess,
                a.ResponseStatusCode,
                a.ResponseBodySummary,
                a.DurationMs,
                a.AttemptedAtUtc
            )).ToList()
        );
    }

    public async Task<MerchantWebhookDeliveryDto> RetryMerchantDeliveryAsync(
        Guid userId,
        Guid deliveryId,
        CancellationToken ct = default)
    {
        var (merchant, appIds) = await GetMerchantAndAppIdsAsync(userId, ct);

        var delivery = await dbContext.WebhookDeliveries
            .FirstOrDefaultAsync(d => d.Id == deliveryId, ct);

        if (delivery is null)
        {
            throw new DomainException(404, "webhook.delivery_not_found", "Webhook delivery record not found.");
        }

        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == delivery.WebhookEndpointId && appIds.Contains(e.ApplicationId), ct);

        if (endpoint is null)
        {
            throw new DomainException(403, "webhook.access_denied", "You do not have permission to retry this delivery record.");
        }

        if (!endpoint.IsActive)
        {
            throw new DomainException(400, "webhook.endpoint_inactive", "Cannot retry webhook delivery for an inactive or disabled endpoint.");
        }

        await ExecuteRedeliveryAsync(delivery, endpoint, ct);

        return await GetMerchantDeliveryDetailAsync(userId, deliveryId, ct);
    }

    public async Task<IReadOnlyList<WebhookDeliveryDto>> ListDeliveriesAsync(Guid endpointId, CancellationToken ct = default)
    {
        var deliveries = await dbContext.WebhookDeliveries
            .AsNoTracking()
            .Where(x => x.WebhookEndpointId == endpointId)
            .OrderByDescending(x => x.CreatedAtUtc)
            .Take(50)
            .ToListAsync(ct);

        var deliveryIds = deliveries.Select(d => d.Id).ToList();
        var attempts = await dbContext.WebhookDeliveryAttempts
            .AsNoTracking()
            .Where(a => deliveryIds.Contains(a.WebhookDeliveryId))
            .OrderByDescending(a => a.AttemptedAtUtc)
            .ToListAsync(ct);

        var endpoint = await dbContext.WebhookEndpoints.AsNoTracking().FirstOrDefaultAsync(e => e.Id == endpointId, ct);

        return deliveries.Select(d =>
        {
            var latestAttempt = attempts.FirstOrDefault(a => a.WebhookDeliveryId == d.Id);
            return new WebhookDeliveryDto(
                d.Id,
                d.WebhookEndpointId,
                EventCatalog.ToEventCode(d.EventType),
                WebhookSecurity.MaskSensitivePayload(d.PayloadJson),
                d.Status.ToString(),
                d.AttemptCount,
                d.CompletedAtUtc,
                latestAttempt?.ResponseStatusCode,
                latestAttempt?.DurationMs,
                endpoint?.Url
            );
        }).ToList();
    }

    public async Task<IReadOnlyList<WebhookDeliveryDto>> RetryAsync(Guid deliveryId, CancellationToken ct = default)
    {
        var delivery = await dbContext.WebhookDeliveries
            .FirstOrDefaultAsync(x => x.Id == deliveryId, ct);

        if (delivery is null)
        {
            throw new DomainException(404, "webhook.delivery_not_found", "Webhook delivery record not found.");
        }

        var endpoint = await dbContext.WebhookEndpoints
            .FirstOrDefaultAsync(e => e.Id == delivery.WebhookEndpointId, ct);

        if (endpoint == null || !endpoint.IsActive)
        {
            throw new DomainException(400, "webhook.endpoint_inactive", "Cannot retry webhook delivery for an inactive or disabled endpoint.");
        }

        await ExecuteRedeliveryAsync(delivery, endpoint, ct);

        return await ListDeliveriesAsync(delivery.WebhookEndpointId, ct);
    }

    private async Task ExecuteRedeliveryAsync(WebhookDelivery delivery, WebhookEndpoint endpoint, CancellationToken ct)
    {
        var parts = endpoint.SecretHash.Split('|');
        var encrypted = parts.Length > 1 ? parts[1] : endpoint.SecretHash;
        var rawSecret = endpoint.SecretHash.Contains('|') ? DecryptSecret(encrypted) : null;
        if (string.IsNullOrWhiteSpace(rawSecret))
        {
            // A secret the merchant doesn't hold would make the resent event unverifiable.
            throw new DomainException(400, "webhook.secret_unavailable", "This endpoint's signing secret was revoked or can't be read. Rotate the secret, then resend.");
        }

        var eventCode = EventCatalog.ToEventCode(delivery.EventType);
        var payload = delivery.PayloadJson;
        if (string.IsNullOrWhiteSpace(payload))
        {
            var isSandbox = rawSecret.StartsWith(WebhookSecurity.SecretTestPrefix, StringComparison.OrdinalIgnoreCase);
            var payloadObj = new
            {
                id = $"evt_{Guid.NewGuid():N}",
                @event = eventCode,
                created_at = DateTime.UtcNow.ToString("o"),
                correlation_id = delivery.CorrelationId,
                livemode = !isSandbox,
                delivery_attempt = delivery.AttemptCount + 1,
                data = new
                {
                    event_type = eventCode,
                    endpoint_id = endpoint.Id,
                    retried_at = DateTime.UtcNow
                }
            };
            payload = JsonSerializer.Serialize(payloadObj);
            delivery.PayloadJson = payload;
        }

        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var signature = WebhookSecurity.ComputeSignature(payload, rawSecret, timestamp);
        var signatureHeader = WebhookSecurity.FormatSignatureHeader(timestamp, signature);

        delivery.AttemptCount++;
        delivery.NextRetryAtUtc = null;
        delivery.UpdatedAtUtc = DateTime.UtcNow;

        var stopwatch = Stopwatch.StartNew();
        int? statusCode = null;
        string? responseSnippet = null;
        bool isSuccess = false;

        try
        {
            // SSRF protection: the guarded client re-checks the resolved address on every connection
            // (registration-time checks can be bypassed by re-pointing DNS) and never follows redirects.
            using var client = _httpClientFactory.CreateClient(OutboundUrlGuard.ClientName);
            client.Timeout = TimeSpan.FromSeconds(6);

            using var message = new HttpRequestMessage(HttpMethod.Post, endpoint.Url)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            message.Headers.Add(WebhookSecurity.HeaderSignature, signatureHeader);
            message.Headers.Add("User-Agent", "AllTech-Webhook-Dispatcher/2.0");
            // Same headers as the original delivery, so the merchant can de-duplicate on the event id.
            message.Headers.Add("X-Event-Id", EventIdOf(payload) ?? delivery.CorrelationId);
            message.Headers.Add("X-Event-Type", eventCode);

            var response = await client.SendAsync(message, ct);
            stopwatch.Stop();

            statusCode = (int)response.StatusCode;
            isSuccess = response.IsSuccessStatusCode;
            responseSnippet = await response.Content.ReadAsStringAsync(ct);
            if (responseSnippet.Length > 300) responseSnippet = responseSnippet[..300];

            delivery.Status = isSuccess ? WebhookDeliveryStatus.Succeeded : WebhookDeliveryStatus.Failed;
            delivery.CompletedAtUtc = DateTime.UtcNow;

            var attempt = new WebhookDeliveryAttempt
            {
                WebhookDeliveryId = delivery.Id,
                AttemptNumber = delivery.AttemptCount,
                IsSuccess = isSuccess,
                ResponseStatusCode = statusCode,
                ResponseBodySummary = responseSnippet,
                DurationMs = stopwatch.ElapsedMilliseconds,
                AttemptedAtUtc = DateTime.UtcNow
            };
            dbContext.WebhookDeliveryAttempts.Add(attempt);
            await dbContext.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            delivery.Status = WebhookDeliveryStatus.Failed;
            delivery.CompletedAtUtc = DateTime.UtcNow;

            var attempt = new WebhookDeliveryAttempt
            {
                WebhookDeliveryId = delivery.Id,
                AttemptNumber = delivery.AttemptCount,
                IsSuccess = false,
                ResponseStatusCode = null,
                ResponseBodySummary = ex.Message,
                DurationMs = stopwatch.ElapsedMilliseconds,
                AttemptedAtUtc = DateTime.UtcNow
            };
            dbContext.WebhookDeliveryAttempts.Add(attempt);
            await dbContext.SaveChangesAsync(ct);
        }
    }

    private async Task ValidateWebhookUrlAsync(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            throw new DomainException(400, "webhook.url_required", "Webhook destination URL is required.");
        }

        var trimmedUrl = url.Trim();
        if (!Uri.TryCreate(trimmedUrl, UriKind.Absolute, out var uri))
        {
            throw new DomainException(400, "webhook.invalid_url", "Webhook destination URL must be a valid absolute URL.");
        }

        var isLocalhost = uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                          uri.Host.Equals("127.0.0.1") ||
                          uri.Host.Equals("::1");

        var isDevOrSandbox = envContext.IsSandbox || envContext.Current == AppEnvironment.Development;

        if (uri.Scheme != Uri.UriSchemeHttps)
        {
            if (isLocalhost && isDevOrSandbox)
            {
                // Allowed for local echo testing
            }
            else
            {
                throw new DomainException(400, "webhook.invalid_url", "Webhook destination URL must use secure HTTPS scheme.");
            }
        }

        if (isLocalhost && isDevOrSandbox)
        {
            return;
        }

        try
        {
            var addresses = await Dns.GetHostAddressesAsync(uri.DnsSafeHost);
            if (addresses.Length == 0)
            {
                throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination host could not be resolved.");
            }

            foreach (var ip in addresses)
            {
                if (IPAddress.IsLoopback(ip))
                {
                    throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a loopback address.");
                }

                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    var bytes = ip.GetAddressBytes();
                    // 10.0.0.0/8
                    if (bytes[0] == 10)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a private network (10.0.0.0/8).");

                    // 172.16.0.0/12
                    if (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a private network (172.16.0.0/12).");

                    // 192.168.0.0/16
                    if (bytes[0] == 192 && bytes[1] == 168)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a private network (192.168.0.0/16).");

                    // 169.254.0.0/16 (Link-local & Cloud Metadata 169.254.169.254)
                    if (bytes[0] == 169 && bytes[1] == 254)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a cloud metadata or link-local address.");

                    // 127.0.0.0/8
                    if (bytes[0] == 127)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a loopback address.");

                    // 0.0.0.0/8
                    if (bytes[0] == 0)
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to an invalid address.");
                }
                else if (ip.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    if (ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast)
                    {
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a reserved IPv6 address.");
                    }
                    var bytes = ip.GetAddressBytes();
                    if ((bytes[0] & 0xfe) == 0xfc)
                    {
                        throw new DomainException(400, "webhook.ssrf_detected", "Webhook destination URL resolves to a private IPv6 address.");
                    }
                }
            }
        }
        catch (DomainException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new DomainException(400, "webhook.ssrf_detected", $"Failed to validate destination URL host: {ex.Message}");
        }
    }

    private async Task<Merchant> GetMerchantForUserAsync(Guid userId, CancellationToken ct)
    {
        if (userId != Guid.Empty)
        {
            var merchantUser = await dbContext.MerchantUsers
                .AsNoTracking()
                .Where(mu => mu.UserId == userId && mu.MerchantId.HasValue && mu.Status == MerchantUserStatus.Active)
                .OrderByDescending(mu => mu.CreatedAtUtc)
                .FirstOrDefaultAsync(ct);

            if (merchantUser?.MerchantId != null)
            {
                var merchantById = await dbContext.Merchants
                    .FirstOrDefaultAsync(m => m.Id == merchantUser.MerchantId.Value, ct);

                if (merchantById != null)
                {
                    return merchantById;
                }
            }
        }

        throw new DomainException(404, "merchant.not_found", "No active merchant association found for this user.");
    }

    public async Task<IReadOnlyList<InternalWebhookEndpointDto>> GetEndpointsForDeliveryAsync(
        Guid merchantId,
        CancellationToken ct = default)
    {
        var merchant = await dbContext.Merchants.AsNoTracking().FirstOrDefaultAsync(m => m.Id == merchantId, ct);
        if (merchant == null)
        {
            return [];
        }

        // Same merchant-to-developer match the portal uses when the merchant registers endpoints.
        var dev = await dbContext.Developers
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);
        if (dev == null)
        {
            return [];
        }

        var apps = await dbContext.Applications
            .AsNoTracking()
            .Where(a => a.DeveloperId == dev.Id && a.IsActive)
            .Select(a => new { a.Id, a.Environment })
            .ToListAsync(ct);
        if (apps.Count == 0)
        {
            return [];
        }

        var appIds = apps.Select(a => a.Id).ToList();
        var endpoints = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .Where(e => appIds.Contains(e.ApplicationId))
            .ToListAsync(ct);

        var endpointIds = endpoints.Select(e => e.Id).ToList();
        var subscriptions = await dbContext.WebhookSubscriptions
            .AsNoTracking()
            .Where(s => endpointIds.Contains(s.WebhookEndpointId) && s.IsActive)
            .Select(s => new { s.WebhookEndpointId, s.EventType })
            .ToListAsync(ct);

        return endpoints.Select(e =>
        {
            var environment = apps.First(a => a.Id == e.ApplicationId).Environment;
            return new InternalWebhookEndpointDto(
                e.Id,
                e.Url,
                e.IsActive,
                environment != AppEnvironment.Production,
                ReadSigningSecret(e.SecretHash),
                subscriptions.Where(s => s.WebhookEndpointId == e.Id).Select(s => s.EventType.ToString()).Distinct().ToList());
        }).ToList();
    }

    public async Task<bool> RecordDeliveryAttemptAsync(InternalWebhookDeliveryReport report, CancellationToken ct = default)
    {
        if (!EventCatalog.TryMapToEnum(report.EventType, out var eventType))
        {
            return false; // not an event the portal knows; nothing to show
        }

        // The endpoint must belong to the merchant the Payment module says the event is for.
        var owned = (await GetEndpointsForDeliveryAsync(report.MerchantId, ct)).Any(e => e.Id == report.EndpointId);
        if (!owned)
        {
            return false;
        }

        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await UpsertDeliveryAsync(report, eventType, ct);
                return true;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Two reports for a new delivery raced on its id: the other one created it, so update it.
                dbContext.ChangeTracker.Clear();
            }
        }
    }

    private async Task UpsertDeliveryAsync(InternalWebhookDeliveryReport report, WebhookEventType eventType, CancellationToken ct)
    {
        var delivery = await dbContext.WebhookDeliveries.FirstOrDefaultAsync(d => d.Id == report.DeliveryId, ct);
        if (delivery == null)
        {
            delivery = new WebhookDelivery
            {
                Id = report.DeliveryId,
                WebhookEndpointId = report.EndpointId,
                EventType = eventType,
                CorrelationId = report.EventId,
                PayloadJson = report.PayloadJson,
                CreatedAtUtc = report.AttemptedAtUtc
            };
            dbContext.WebhookDeliveries.Add(delivery);
        }

        // Attempts can be reported out of order or twice; keep each attempt number once, and let the
        // delivery reflect the latest attempt.
        var known = await dbContext.WebhookDeliveryAttempts
            .AnyAsync(a => a.WebhookDeliveryId == report.DeliveryId && a.AttemptNumber == report.AttemptNumber, ct);
        if (!known)
        {
            dbContext.WebhookDeliveryAttempts.Add(new WebhookDeliveryAttempt
            {
                WebhookDeliveryId = report.DeliveryId,
                AttemptNumber = report.AttemptNumber,
                IsSuccess = report.IsSuccess,
                ResponseStatusCode = report.ResponseStatusCode,
                ResponseBodySummary = Truncate(report.ResponseSummary, 300),
                DurationMs = report.DurationMs,
                AttemptedAtUtc = report.AttemptedAtUtc
            });
        }

        if (report.AttemptNumber >= delivery.AttemptCount)
        {
            delivery.AttemptCount = report.AttemptNumber;
            delivery.Status = report.IsSuccess ? WebhookDeliveryStatus.Succeeded
                : report.WillRetry ? WebhookDeliveryStatus.Retrying
                : WebhookDeliveryStatus.Failed;
            delivery.NextRetryAtUtc = report.WillRetry ? report.NextRetryAtUtc : null;
            delivery.CompletedAtUtc = report.WillRetry ? null : report.AttemptedAtUtc;
            delivery.UpdatedAtUtc = DateTime.UtcNow;
        }

        await dbContext.SaveChangesAsync(ct);
    }

    private static string? Truncate(string? value, int max)
        => value is null || value.Length <= max ? value : value[..max];

    /// <summary>
    /// The secret the merchant holds, from the stored "{hash}|{encrypted}" value; null when the
    /// secret was revoked or can't be decrypted, so nothing is ever signed with a made-up secret.
    /// </summary>
    private static string? EventIdOf(string payloadJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(payloadJson);
            return doc.RootElement.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private string? ReadSigningSecret(string stored)
    {
        var separator = stored.IndexOf('|');
        if (separator < 0 || separator == stored.Length - 1)
        {
            return null;
        }

        var secret = DecryptSecret(stored[(separator + 1)..]);
        return string.IsNullOrWhiteSpace(secret) ? null : secret;
    }

    public async Task<string?> ResolveActiveSigningSecretAsync(
        Guid merchantId,
        string callbackUrl,
        bool isSandbox,
        CancellationToken ct = default)
    {
        if (merchantId == Guid.Empty || string.IsNullOrWhiteSpace(callbackUrl))
        {
            return null;
        }

        var merchant = await dbContext.Merchants
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == merchantId, ct);
        if (merchant == null)
        {
            return null;
        }

        var dev = await dbContext.Developers
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);
        if (dev == null)
        {
            return null;
        }

        var environment = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
        var appIds = await dbContext.Applications
            .AsNoTracking()
            .Where(a => a.DeveloperId == dev.Id && a.IsActive && a.Environment == environment)
            .Select(a => a.Id)
            .ToListAsync(ct);

        var endpoint = await dbContext.WebhookEndpoints
            .AsNoTracking()
            .FirstOrDefaultAsync(e => appIds.Contains(e.ApplicationId) && e.IsActive && e.Url == callbackUrl, ct);
        if (endpoint == null || !endpoint.SecretHash.Contains('|'))
        {
            return null;
        }

        return DecryptSecret(endpoint.SecretHash.Split('|')[1]);
    }

    private async Task<(Merchant Merchant, List<Guid> AppIds)> GetMerchantAndAppIdsAsync(Guid userId, CancellationToken ct)
    {
        var merchant = await GetMerchantForUserAsync(userId, ct);
        var dev = await dbContext.Developers
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);

        if (dev == null)
        {
            return (merchant, new List<Guid>());
        }

        var appIds = await dbContext.Applications
            .Where(a => a.DeveloperId == dev.Id && a.IsActive)
            .Select(a => a.Id)
            .ToListAsync(ct);

        return (merchant, appIds);
    }

    private async Task<DeveloperApplication> GetOrCreateDefaultAppForMerchantAsync(
        Merchant merchant,
        bool isSandbox,
        CancellationToken ct)
    {
        var dev = await dbContext.Developers
            .FirstOrDefaultAsync(d => d.Id == merchant.Id || d.Email == (merchant.SupportEmail ?? merchant.Name), ct);

        if (dev == null)
        {
            dev = new DeveloperEntity
            {
                Id = merchant.Id,
                Email = !string.IsNullOrWhiteSpace(merchant.SupportEmail)
                    ? merchant.SupportEmail
                    : $"{merchant.Name.ToLowerInvariant().Replace(" ", "")}@merchant.AllTech.et",
                FullName = merchant.TradingName ?? merchant.Name,
                CompanyName = merchant.LegalName ?? merchant.Name,
                Status = DeveloperStatus.Verified,
                VerifiedAtUtc = DateTime.UtcNow
            };
            dbContext.Developers.Add(dev);
            await dbContext.SaveChangesAsync(ct);
        }

        var targetEnv = isSandbox ? AppEnvironment.Development : AppEnvironment.Production;
        var app = await dbContext.Applications
            .FirstOrDefaultAsync(a => a.DeveloperId == dev.Id && a.IsActive && a.Environment == targetEnv, ct);

        if (app == null)
        {
            app = new DeveloperApplication
            {
                DeveloperId = dev.Id,
                Name = $"{merchant.TradingName ?? merchant.Name} {(isSandbox ? "Sandbox" : "Production")} App",
                ApplicationType = "Web",
                Environment = targetEnv,
                IsActive = true
            };
            dbContext.Applications.Add(app);
            await dbContext.SaveChangesAsync(ct);
        }

        return app;
    }

    private string EncryptSecret(string plainSecret) => secretCipher.Encrypt(plainSecret);

    private string? DecryptSecret(string encrypted) => secretCipher.Decrypt(encrypted);
}