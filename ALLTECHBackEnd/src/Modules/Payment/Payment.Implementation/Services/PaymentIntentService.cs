using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Security;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Payments.Implementation.Services;

public class PaymentIntentService : IPaymentIntentService
{
    private readonly PaymentDbContext _dbContext;
    private readonly IEnumerable<IProviderAdapter> _adapters;
    private readonly ILedgerService _ledgerService;
    private readonly IOutboxService _outboxService;
    private readonly IPaymentNotificationService _notificationService;
    private readonly IRiskService _riskService;
    private readonly IWebhookDeliveryService _webhookDelivery;
    private readonly ITransactionEventService? _transactionEvents;
    private readonly IMerchantApiClient? _merchantApiClient;
    private readonly IReturnSignatureService _returnSignatureService;
    private readonly IEnvironmentContext _envContext;
    private readonly ILogger<PaymentIntentService> _logger;

    public PaymentIntentService(
        PaymentDbContext dbContext,
        IEnumerable<IProviderAdapter> adapters,
        ILedgerService ledgerService,
        IOutboxService outboxService,
        IPaymentNotificationService notificationService,
        IRiskService riskService,
        IWebhookDeliveryService webhookDelivery,
        IReturnSignatureService returnSignatureService,
        IEnvironmentContext envContext,
        ILogger<PaymentIntentService> logger,
        IMerchantApiClient? merchantApiClient = null,
        ITransactionEventService? transactionEvents = null)
    {
        _dbContext = dbContext;
        _adapters = adapters;
        _ledgerService = ledgerService;
        _outboxService = outboxService;
        _notificationService = notificationService;
        _riskService = riskService;
        _webhookDelivery = webhookDelivery;
        _logger = logger;
        _merchantApiClient = merchantApiClient;
        _transactionEvents = transactionEvents;
        _returnSignatureService = returnSignatureService;
        _envContext = envContext;
    }

    public async Task<PaymentIntentDto> CreateIntentAsync(
        CreatePaymentIntentRequestDto request,
        CancellationToken cancellationToken = default)
    {
        if (request.MerchantId == Guid.Empty)
            throw new DomainException(StatusCodes.Status400BadRequest, "merchant.required", "MerchantId is required.");

        if (request.Amount <= 0)
            throw new DomainException(StatusCodes.Status400BadRequest, "payment.invalid_amount", "Payment amount must be greater than zero.");

        string? resolvedMerchantName = request.MerchantName;
        string? resolvedSupportEmail = request.SupportEmail;
        string? resolvedSupportPhone = request.SupportPhone;

        if (_merchantApiClient is not null)
        {
            var merchant = await _merchantApiClient.GetMerchantAsync(request.MerchantId, cancellationToken);
            if (merchant is null)
            {
                throw new DomainException(
                    StatusCodes.Status404NotFound,
                    "merchant.not_found",
                    $"Merchant '{request.MerchantId}' was not found.");
            }

            if (!string.Equals(merchant.Status, "Active", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(merchant.Status, "Approved", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainException(
                    StatusCodes.Status400BadRequest,
                    "merchant.inactive",
                    $"Merchant '{merchant.BusinessName}' is {merchant.Status} and cannot accept payments.");
            }

            resolvedMerchantName ??= merchant.BusinessName;
            resolvedSupportEmail ??= merchant.SupportEmail;
            resolvedSupportPhone ??= merchant.SupportPhone;
        }

        // A blank key means "no idempotency", not the key "": otherwise every keyless request after
        // the first would silently get the first payment back.
        var idempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey) ? null : request.IdempotencyKey.Trim();

        if (idempotencyKey is not null)
        {
            var existing = await FindByIdempotencyKeyAsync(request.MerchantId, idempotencyKey, cancellationToken);
            if (existing != null)
                return ReplayOrConflict(existing, request);
        }

        var metadataDict = new Dictionary<string, string>
        {
            ["CustomerName"] = request.CustomerName ?? string.Empty,
            ["CustomerPhone"] = request.CustomerPhone ?? string.Empty,
            ["CustomerEmail"] = request.CustomerEmail ?? string.Empty,
            ["PreferredProvider"] = request.PreferredProvider ?? string.Empty,
            ["WebhookUrl"] = request.WebhookUrl ?? string.Empty
        };

        // Test-key (sandbox) intents are recorded here, at creation, from the caller's
        // credentials. Later payment calls come from the browser without a key, so the
        // intent is the only place that can carry the sandbox mode forward.
        var isSandboxCreate = _envContext.IsSandbox == true;
        if (isSandboxCreate) IntentSandboxMode.Mark(metadataDict);

        if (!string.IsNullOrWhiteSpace(resolvedMerchantName)) metadataDict["MerchantName"] = resolvedMerchantName;
        if (!string.IsNullOrWhiteSpace(request.LogoUrl)) metadataDict["LogoUrl"] = request.LogoUrl;
        if (!string.IsNullOrWhiteSpace(request.PrimaryColor)) metadataDict["PrimaryColor"] = request.PrimaryColor;
        if (!string.IsNullOrWhiteSpace(request.AccentColor)) metadataDict["AccentColor"] = request.AccentColor;
        if (!string.IsNullOrWhiteSpace(resolvedSupportEmail)) metadataDict["SupportEmail"] = resolvedSupportEmail;
        if (!string.IsNullOrWhiteSpace(resolvedSupportPhone)) metadataDict["SupportPhone"] = resolvedSupportPhone;

        var metadata = JsonSerializer.Serialize(metadataDict);

        var customerId = await EnsureCustomerAsync(
            request.MerchantId,
            request.CustomerName,
            request.CustomerEmail,
            request.CustomerPhone,
            cancellationToken);

        var intent = new PaymentIntent
        {
            MerchantId = request.MerchantId,
            CustomerId = customerId,
            MerchantOrderId = request.MerchantOrderId,
            IdempotencyKey = idempotencyKey,
            Description = request.Description,
            Amount = request.Amount,
            Currency = request.Currency,
            Status = "created",
            IsSandbox = isSandboxCreate,
            PreferredProvider = request.PreferredProvider,
            ReturnUrl = request.ReturnUrl,
            CancelUrl = request.CancelUrl,
            ExpiresAt = DateTime.UtcNow.AddMinutes(30),
            Metadata = metadata
        };

        _dbContext.PaymentIntents.Add(intent);
        try
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (idempotencyKey is not null)
        {
            // A concurrent request with the same key won the unique (MerchantId, IdempotencyKey) index.
            _dbContext.ChangeTracker.Clear();
            var winner = await FindByIdempotencyKeyAsync(request.MerchantId, idempotencyKey, cancellationToken);
            if (winner is null) throw;
            return ReplayOrConflict(winner, request);
        }

        await RecordTransitionSafelyAsync(intent, "payment.created", fromStatus: null,
            cancellationToken: cancellationToken);

        return MapToDto(intent);
    }

    public async Task<PaymentIntentDto?> GetIntentByIdAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (intent == null) return null;

        var dto = MapToDto(intent);

        if (_merchantApiClient is not null &&
            (string.IsNullOrWhiteSpace(dto.MerchantName) || dto.MerchantName == "Verified AllTech Merchant"))
        {
            var merchant = await _merchantApiClient.GetMerchantAsync(intent.MerchantId, cancellationToken);
            if (merchant is not null)
            {
                var realName = merchant.BusinessName;
                var updatedBranding = (dto.Branding ?? new MerchantBrandingDto()) with
                {
                    BusinessName = realName,
                    SupportEmail = !string.IsNullOrWhiteSpace(dto.Branding?.SupportEmail) && dto.Branding.SupportEmail != "support@alltech.et"
                        ? dto.Branding.SupportEmail
                        : merchant.SupportEmail,
                    SupportPhone = !string.IsNullOrWhiteSpace(dto.Branding?.SupportPhone) && dto.Branding.SupportPhone != "+251911000000"
                        ? dto.Branding.SupportPhone
                        : merchant.SupportPhone
                };

                dto = dto with
                {
                    MerchantName = realName,
                    Title = intent.Description ?? realName,
                    Branding = updatedBranding
                };
            }
        }

        return WithSignedReturnUrl(intent, dto);
    }

    public async Task<ProcessPaymentResultDto> ProcessPaymentAsync(
        ProcessPaymentRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .FirstOrDefaultAsync(x => x.Id == request.IntentId, cancellationToken);

        if (intent == null)
            throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found.");

        if (intent.ExpiresAt.HasValue && intent.ExpiresAt.Value < DateTime.UtcNow)
        {
            var priorStatusBeforeExpiry = intent.Status;
            intent.Status = "expired";
            await _dbContext.SaveChangesAsync(cancellationToken);
            await RecordTransitionSafelyAsync(intent, "payment.expired", priorStatusBeforeExpiry,
                reason: "Intent expired before payment", cancellationToken: cancellationToken);
            throw new DomainException(StatusCodes.Status400BadRequest, "payment.expired", "Checkout session has expired. Please initiate a new payment.");
        }

        if (intent.Status == "succeeded")
        {
            return new ProcessPaymentResultDto { Success = true, AttemptReference = "ALREADY_PAID" };
        }

        // Update intent customer details if provided during checkout
        if (!string.IsNullOrWhiteSpace(request.PayerName) || !string.IsNullOrWhiteSpace(request.PayerPhone) || !string.IsNullOrWhiteSpace(request.PayerEmail))
        {
            try
            {
                var metaDict = !string.IsNullOrWhiteSpace(intent.Metadata) && intent.Metadata != "{}"
                    ? JsonSerializer.Deserialize<Dictionary<string, string>>(intent.Metadata) ?? new Dictionary<string, string>()
                    : new Dictionary<string, string>();

                if (!string.IsNullOrWhiteSpace(request.PayerName)) metaDict["CustomerName"] = request.PayerName;
                if (!string.IsNullOrWhiteSpace(request.PayerPhone)) metaDict["CustomerPhone"] = request.PayerPhone;
                if (!string.IsNullOrWhiteSpace(request.PayerEmail)) metaDict["CustomerEmail"] = request.PayerEmail;

                intent.Metadata = JsonSerializer.Serialize(metaDict);

                var customerId = await EnsureCustomerAsync(
                    intent.MerchantId,
                    request.PayerName ?? metaDict.GetValueOrDefault("CustomerName"),
                    request.PayerEmail ?? metaDict.GetValueOrDefault("CustomerEmail"),
                    request.PayerPhone ?? metaDict.GetValueOrDefault("CustomerPhone"),
                    cancellationToken);
                if (customerId.HasValue)
                {
                    intent.CustomerId = customerId;
                }
            }
            catch
            {
                // Preserve existing metadata if deserialization fails
            }
        }

        var riskCustomerEmail = request.PayerEmail;
        if (string.IsNullOrWhiteSpace(riskCustomerEmail))
        {
            try
            {
                using var doc = JsonDocument.Parse(intent.Metadata);
                if (doc.RootElement.TryGetProperty("CustomerEmail", out var ce)) riskCustomerEmail = ce.GetString();
            }
            catch { }
        }

        var riskResult = await _riskService.EvaluatePaymentRiskAsync(new RiskEvaluationRequestDto(
            intent.MerchantId,
            intent.Amount,
            intent.Currency,
            ClientIp: null,
            CustomerPhone: request.PayerPhone,
            CustomerEmail: riskCustomerEmail,
            PaymentMethod: request.ProviderCode), cancellationToken);

        if (!riskResult.Allowed)
        {
            _logger.LogWarning("Payment attempt blocked by fraud shield: {Reason}", riskResult.Reason);
            return new ProcessPaymentResultDto
            {
                Success = false,
                AttemptReference = "FRAUD_BLOCKED",
                ErrorMessage = riskResult.Reason ?? "Payment declined by fraud shield."
            };
        }

        await _riskService.RecordVelocityAsync(intent.MerchantId, null, request.PayerPhone, intent.Amount, cancellationToken);

        var adapter = ResolveAdapter(request.ProviderCode);
        var attemptRef = $"ATT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..26];

        var attempt = new PaymentAttempt
        {
            PaymentIntentId = intent.Id,
            IsSandbox = IsSandboxIntent(intent),
            MerchantId = intent.MerchantId,
            ProviderCode = adapter.ProviderCode,
            Amount = intent.Amount,
            Currency = intent.Currency,
            Status = "pending",
            StartedAt = DateTime.UtcNow
        };

        var isSandboxIntent = IsSandboxIntent(intent);
        var adapterResult = await adapter.CreatePaymentAsync(new CreatePaymentRequestDto
        {
            IsSandbox = isSandboxIntent,
            AmountMinorUnits = intent.Amount,
            Currency = intent.Currency,
            PaymentReference = attemptRef,
            AppId = "AllTech-core",
            NotifyUrl = $"/api/v1/payments/webhooks/{adapter.ProviderCode}",
            ReturnUrl = intent.ReturnUrl ?? string.Empty,
            MerchantName = "AllTech Merchant",
            CustomerPhone = request.PayerPhone
        }, cancellationToken);

        var priorStatus = intent.Status;
        attempt.ProviderReference = adapterResult.ProviderReference;
        attempt.Status = adapterResult.Success ? "pending" : "failed";
        attempt.FailureMessage = adapterResult.ErrorMessage;

        intent.Status = adapterResult.Success ? "pending" : "failed";

        _dbContext.PaymentAttempts.Add(attempt);
        await _dbContext.SaveChangesAsync(cancellationToken);

        await RecordTransitionSafelyAsync(intent,
            adapterResult.Success ? "payment.pending" : "payment.failed",
            priorStatus,
            providerCode: request.ProviderCode,
            providerReference: adapterResult.ProviderReference,
            attemptId: attempt.Id,
            cancellationToken: cancellationToken);

        // Sandbox payments return to the hosted checkout pending page, which offers the
        // sandbox "simulate approval" step. Live payments keep the provider's redirect.
        var redirectUrl = adapterResult.RedirectUrl;
        if (isSandboxIntent && adapterResult.Success)
            redirectUrl = $"{CheckoutBaseUrl()}/pending/{CheckoutLinkCipher.Encrypt(intent.Id)}";

        return new ProcessPaymentResultDto
        {
            Success = adapterResult.Success,
            RedirectUrl = redirectUrl,
            AttemptReference = attemptRef,
            ErrorMessage = adapterResult.ErrorMessage
        };
    }

    public async Task<bool> HandleWebhookNotificationAsync(
        string providerCode,
        string rawBody,
        IHeaderDictionary headers,
        CancellationToken cancellationToken = default)
    {
        var adapter = ResolveAdapter(providerCode);
        var evt = await adapter.ParseWebhookAsync(rawBody, headers, cancellationToken);

        if (string.IsNullOrWhiteSpace(evt.OutOrderNo) && string.IsNullOrWhiteSpace(evt.ProviderReference))
        {
            _logger.LogWarning("Webhook missing reference identifier from {Provider}", providerCode);
            return false;
        }

        var attempt = await _dbContext.PaymentAttempts
            .Include(a => a.PaymentIntent)
            .FirstOrDefaultAsync(a => a.ProviderReference == evt.OutOrderNo ||
                                      a.ProviderReference == evt.ProviderReference,
                                 cancellationToken);

        if (attempt == null)
        {
            _logger.LogWarning("Payment attempt not found for webhook {OrderNo}", evt.OutOrderNo);
            return false;
        }

        var outcome = WebhookStatusRules.Classify(evt.TradeStatus);

        if (outcome == WebhookStatusRules.WebhookOutcome.Pending)
        {
            // AT-002: PENDING / UNKNOWN / missing statuses mean the provider is
            // still processing. They must not fail the payment.
            _logger.LogInformation(
                "Webhook from {Provider} reported non-final status '{TradeStatus}' for attempt {AttemptId}; payment remains pending",
                providerCode, evt.TradeStatus, attempt.Id);
        }

        // The callback endpoint is anonymous: never let the body alone move money.
        // Sandbox (test-key) payments move no real money, so their simulated callbacks are applied as before.
        var isSandbox = attempt.IsSandbox ||
                        (attempt.PaymentIntent is { } sandboxCheck && (sandboxCheck.IsSandbox || IsSandboxIntent(sandboxCheck)));
        var decision = ProviderCallbackPolicy.Decide(
            evt.Authenticity, outcome, attempt.AmountMinorUnits, evt.AmountMinorUnits, isSandbox);

        if (decision == ProviderCallbackPolicy.Decision.Refuse)
        {
            _logger.LogWarning(
                "Refused {Provider} callback for attempt {AttemptId}: authenticity {Authenticity}, status '{TradeStatus}', amount {Reported} (expected {Expected})",
                providerCode, attempt.Id, evt.Authenticity, evt.TradeStatus, evt.AmountMinorUnits, attempt.AmountMinorUnits);
            return false;
        }

        if (decision == ProviderCallbackPolicy.Decision.ConfirmWithProvider &&
            !await ConfirmCallbackWithProviderAsync(adapter, attempt, outcome, cancellationToken))
        {
            // Not applied. A 4xx makes a real provider retry; by then its status query may agree.
            return false;
        }

        var priorStatusForEvent = attempt.PaymentIntent?.Status;

        WebhookStatusRules.ApplyOutcome(attempt, attempt.PaymentIntent, evt.TradeStatus);

        await _dbContext.SaveChangesAsync(cancellationToken);

        if (attempt.PaymentIntent != null)
        {
            var eventType = outcome switch
            {
                WebhookStatusRules.WebhookOutcome.Success => "payment.succeeded",
                WebhookStatusRules.WebhookOutcome.Pending => "payment.pending",
                _ => "payment.failed"
            };

            await RecordTransitionSafelyAsync(attempt.PaymentIntent,
                eventType,
                priorStatusForEvent,
                providerCode: providerCode,
                providerReference: evt.ProviderReference ?? evt.OutOrderNo,
                attemptId: attempt.Id,
                reason: $"Provider webhook reported trade status '{evt.TradeStatus}'",
                cancellationToken: cancellationToken);

            if (outcome == WebhookStatusRules.WebhookOutcome.Success)
            {
                await TrySettleLedgerAsync(attempt.PaymentIntent.Id, attempt.Id, cancellationToken);
                await TrySendReceiptNotificationSafelyAsync(attempt.PaymentIntent.Id, cancellationToken);
            }
            // AT-002 follow-up: only final webhook outcomes produce merchant
            // outbox events and outbound merchant callbacks. Interim PENDING
            // webhooks would spam consumers with duplicate transitions.
            if (outcome != WebhookStatusRules.WebhookOutcome.Pending)
            {
                await EnqueueOutboxSafelyAsync(attempt.PaymentIntent, cancellationToken);

                // Merchant notification goes through the outbox above (per-message signing secret,
                // retries). The former direct POST to CallbackUrl signed every event with one
                // hard-coded secret, so anyone could forge events; it has been removed.
            }
        }

        return true;
    }

    /// <summary>
    /// Sandbox-only: completes a test-key (sandbox) intent as succeeded so the simulated
    /// checkout can be exercised end to end. Live intents are always refused.
    /// </summary>
    public async Task<PaymentIntentDto> SimulateSucceedAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (intent == null)
            throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found.");

        if (!IsSandboxIntent(intent))
            throw new DomainException(
                StatusCodes.Status403Forbidden,
                "intent.not_sandbox",
                "Simulated completion is only available for sandbox (test-key) payments.");

        return await ConfirmPaymentStatusAsync(id, "succeeded", cancellationToken);
    }

    public async Task<PaymentIntentDto> ConfirmPaymentStatusAsync(
        Guid id,
        string status,
        CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

        if (intent == null)
            throw new DomainException(StatusCodes.Status404NotFound, "intent.not_found", "Payment intent not found.");

        var priorStatusForConfirm = intent.Status;
        intent.Status = status.ToLowerInvariant();
        await _dbContext.SaveChangesAsync(cancellationToken);

        await RecordTransitionSafelyAsync(intent, $"payment.{intent.Status}", priorStatusForConfirm,
            reason: "Status confirmed via API", cancellationToken: cancellationToken);

        if (intent.Status == "succeeded")
        {
            await TrySettleLedgerAsync(intent.Id, null, cancellationToken);
            await TrySendReceiptNotificationSafelyAsync(intent.Id, cancellationToken);
        }

        await EnqueueOutboxSafelyAsync(intent, cancellationToken);

        return WithSignedReturnUrl(intent, MapToDto(intent));
    }

    /// <summary>Statuses that still wait for the customer to pay. "authorized" is excluded: held funds need a void, not expiry.</summary>
    internal static readonly string[] OpenStatuses = ["created", "pending", "requires_action"];

    public async Task<bool> ExpireIfUnpaidAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var intent = await _dbContext.PaymentIntents.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        var now = DateTime.UtcNow;
        if (intent is null || !OpenStatuses.Contains(intent.Status) || intent.ExpiresAt is null || intent.ExpiresAt > now)
        {
            return false;
        }

        var priorStatus = intent.Status;
        if (_dbContext.Database.IsRelational())
        {
            // Conditional update: if a provider confirmed payment a moment ago, the status no longer
            // matches and nothing is overwritten.
            var rows = await _dbContext.PaymentIntents
                .Where(x => x.Id == id && x.Status == priorStatus)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(x => x.Status, "expired")
                    .SetProperty(x => x.UpdatedAtUtc, now), cancellationToken);
            if (rows == 0)
            {
                return false;
            }
            await _dbContext.Entry(intent).ReloadAsync(cancellationToken);
        }
        else
        {
            intent.Status = "expired";
            intent.UpdatedAtUtc = now;
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        await RecordTransitionSafelyAsync(intent, "payment.expired", priorStatus,
            reason: "Not paid before the payment deadline", cancellationToken: cancellationToken);
        await EnqueueOutboxSafelyAsync(intent, cancellationToken);
        return true;
    }

    public async Task<PagedResult<PaymentIntentSummaryDto>> ListIntentsAsync(
        PaymentIntentListQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        // Merchants only see intents for their current mode: test orders never appear
        // in live lists, and live orders never appear in test lists.
        var isSandbox = _envContext.IsSandbox == true;
        var intents = _dbContext.PaymentIntents
            .AsNoTracking()
            .Where(x => x.MerchantId == query.MerchantId && x.IsSandbox == isSandbox);

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim().ToLowerInvariant();
            intents = intents.Where(x => x.Status == status);
        }

        if (query.From is { } from)
        {
            intents = intents.Where(x => x.CreatedAtUtc >= from);
        }

        if (query.To is { } to)
        {
            intents = intents.Where(x => x.CreatedAtUtc < to);
        }

        if (!string.IsNullOrWhiteSpace(query.Provider))
        {
            var provider = query.Provider.Trim().ToLower();
            intents = intents.Where(x =>
                (x.PreferredProvider != null && x.PreferredProvider.ToLower() == provider) ||
                x.Attempts.Any(a => a.ProviderCode != null && a.ProviderCode.ToLower() == provider));
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim();
            var matchesId = Guid.TryParse(term, out var searchId);
            intents = intents.Where(x =>
                (matchesId && x.Id == searchId) ||
                (x.MerchantOrderId != null && x.MerchantOrderId.Contains(term)) ||
                (x.Description != null && x.Description.Contains(term)) ||
                (x.IdempotencyKey != null && x.IdempotencyKey.Contains(term)) ||
                x.Attempts.Any(a => a.ProviderReference != null && a.ProviderReference.Contains(term)));
        }

        var sortBy = (query.SortBy ?? "createdAt").Trim().ToLowerInvariant();
        var ascending = string.Equals(query.SortDir, "asc", StringComparison.OrdinalIgnoreCase);

        intents = sortBy switch
        {
            "amount" => ascending
                ? intents.OrderBy(x => x.Amount).ThenByDescending(x => x.CreatedAtUtc)
                : intents.OrderByDescending(x => x.Amount).ThenByDescending(x => x.CreatedAtUtc),
            "status" => ascending
                ? intents.OrderBy(x => x.Status).ThenByDescending(x => x.CreatedAtUtc)
                : intents.OrderByDescending(x => x.Status).ThenByDescending(x => x.CreatedAtUtc),
            _ => ascending
                ? intents.OrderBy(x => x.CreatedAtUtc)
                : intents.OrderByDescending(x => x.CreatedAtUtc)
        };

        var totalCount = await intents.CountAsync(cancellationToken);

        var items = await intents
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.MerchantId,
                x.CustomerId,
                x.MerchantOrderId,
                x.Description,
                x.Amount,
                x.Currency,
                x.Status,
                x.PreferredProvider,
                x.Metadata,
                x.CreatedAtUtc,
                x.ExpiresAt
            })
            .ToListAsync(cancellationToken);

        var pageIds = items.Select(x => x.Id).ToList();
        var customerIds = items
            .Where(x => x.CustomerId.HasValue)
            .Select(x => x.CustomerId!.Value)
            .Distinct()
            .ToList();

        var attempts = await _dbContext.PaymentAttempts
            .AsNoTracking()
            .Where(a => pageIds.Contains(a.PaymentIntentId))
            .Select(a => new
            {
                a.PaymentIntentId,
                a.ProviderCode,
                a.Status,
                a.CompletedAt,
                a.CreatedAtUtc
            })
            .ToListAsync(cancellationToken);

        var customers = customerIds.Count == 0
            ? []
            : await _dbContext.Customers
                .AsNoTracking()
                .Where(c => customerIds.Contains(c.Id))
                .Select(c => new { c.Id, c.Name, c.Email, c.Phone })
                .ToListAsync(cancellationToken);

        var mapped = items.Select(x =>
        {
            var intentAttempts = attempts
                .Where(a => a.PaymentIntentId == x.Id)
                .OrderByDescending(a => a.CreatedAtUtc)
                .ToList();
            var latestAttempt = intentAttempts.FirstOrDefault();
            var completedAt = intentAttempts
                .Where(a => a.CompletedAt != null)
                .Select(a => a.CompletedAt)
                .Max();

            var customer = customers.FirstOrDefault(c => c.Id == x.CustomerId);
            var meta = ParseCustomerMetadata(x.Metadata);

            var name = FirstNonEmpty(customer?.Name, meta.Name);
            var email = FirstNonEmpty(customer?.Email, meta.Email);
            var phone = FirstNonEmpty(customer?.Phone, meta.Phone);
            var provider = FirstNonEmpty(latestAttempt?.ProviderCode, x.PreferredProvider);

            return new PaymentIntentSummaryDto
            {
                Id = x.Id,
                MerchantId = x.MerchantId,
                TransactionReference = x.MerchantOrderId ?? x.Id.ToString("N")[..8].ToUpperInvariant(),
                OrderReference = x.MerchantOrderId,
                Description = x.Description,
                Amount = x.Amount,
                Currency = x.Currency,
                Status = x.Status,
                PaymentMethod = provider,
                ProviderCode = provider,
                PreferredProvider = x.PreferredProvider,
                CustomerName = name,
                CustomerEmailMasked = ContactMasking.MaskEmail(email),
                CustomerPhoneMasked = ContactMasking.MaskPhone(phone),
                CreatedAtUtc = AsUtc(x.CreatedAtUtc),
                CompletedAtUtc = completedAt,
                ExpiresAtUtc = AsUtc(x.ExpiresAt)
            };
        }).ToList();

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);
        return new PagedResult<PaymentIntentSummaryDto>(page, pageSize, totalCount, totalPages, mapped);
    }

    private async Task TrySettleLedgerAsync(Guid intentId, Guid? attemptId, CancellationToken ct)
    {
        try
        {
            await _ledgerService.SettlePaymentToLedgerAsync(intentId, attemptId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to settle payment intent {IntentId} to ledger", intentId);
        }
    }

    /// <summary>
    /// Records one append-only transition event (PAY-01-T09). Audit writes must
    /// never fail the payment flow, hence the swallow-and-log contract.
    /// </summary>
    private async Task RecordTransitionSafelyAsync(
        PaymentIntent intent,
        string eventType,
        string? fromStatus,
        string? providerCode = null,
        string? providerReference = null,
        Guid? attemptId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (_transactionEvents == null) return;

        try
        {
            await _transactionEvents.AppendAsync(new TransactionEventRequest(
                intent.Id,
                eventType,
                fromStatus,
                intent.Status,
                PaymentAttemptId: attemptId,
                ProviderCode: providerCode,
                ProviderReference: providerReference,
                ActorType: "system",
                Reason: reason), cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to record transaction event {EventType} for intent {IntentId}", eventType, intent.Id);
        }
    }

    private async Task EnqueueOutboxSafelyAsync(PaymentIntent intent, CancellationToken ct)
    {
        try
        {
            await _outboxService.EnqueuePaymentEventAsync(
                intent,
                $"payment.{intent.Status}",
                webhookUrl: null,
                signingSecret: null,
                cancellationToken: ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to enqueue outbox event for payment intent {IntentId}", intent.Id);
        }
    }

    /// <summary>
    /// ALL-Tech Payment no longer sends receipts by default: the merchant renders its own receipt from
    /// the signed payment webhook. Set AllTech_SEND_PLATFORM_RECEIPTS=true to re-enable the
    /// platform email and SMS receipts.
    /// </summary>

    private async Task TrySendReceiptNotificationSafelyAsync(Guid intentId, CancellationToken ct)
    {
        if (!AllTech.Payments.Implementation.Security.PlatformReceipts.Enabled())
        {
            return;
        }

        try
        {
            await _notificationService.SendPaymentReceiptAsync(intentId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send receipt notification for payment intent {IntentId}", intentId);
        }
    }

    private static string CheckoutBaseUrl() =>
        (Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074").TrimEnd('/');

    private static bool IsSandboxIntent(PaymentIntent intent) => IntentSandboxMode.IsSandbox(intent.Metadata);

    /// <summary>
    /// Asks the provider whether an unverified callback's final outcome is true. Only providers with a
    /// real status query can confirm; stub adapters always claim "paid", so they are never asked.
    /// </summary>
    private async Task<bool> ConfirmCallbackWithProviderAsync(
        IProviderAdapter adapter,
        PaymentAttempt attempt,
        WebhookStatusRules.WebhookOutcome outcome,
        CancellationToken cancellationToken)
    {
        var providerCode = attempt.ProviderCode ?? adapter.ProviderCode;
        if (!ProviderCallbackPolicy.LiveQueryProviders.Contains(providerCode))
        {
            _logger.LogError(
                "Unverified {Provider} callback for live attempt {AttemptId} ignored: this provider can neither verify callbacks nor be queried yet",
                providerCode, attempt.Id);
            return false;
        }

        try
        {
            var status = await adapter.QueryPaymentAsync(attempt.ProviderReference!, cancellationToken);
            if (ProviderCallbackPolicy.ProviderConfirms(outcome, status, attempt.AmountMinorUnits))
            {
                return true;
            }

            _logger.LogWarning(
                "Unverified {Provider} callback for attempt {AttemptId} says {Outcome}, but the provider reports '{RawStatus}' (paid amount {Paid}, expected {Expected}); not applied",
                providerCode, attempt.Id, outcome, status.RawStatus, status.PaidAmountMinorUnits, attempt.AmountMinorUnits);
            return false;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Could not confirm {Provider} callback for attempt {AttemptId} with the provider; not applied", providerCode, attempt.Id);
            return false;
        }
    }

    private Task<PaymentIntent?> FindByIdempotencyKeyAsync(Guid merchantId, string key, CancellationToken cancellationToken)
        => _dbContext.PaymentIntents
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.MerchantId == merchantId && x.IdempotencyKey == key, cancellationToken);

    /// <summary>
    /// Same key, same payment → return the original (a safe retry). Same key, different amount,
    /// currency or order → 409: the caller reused a key for a new payment, and silently returning
    /// the old one would make them think a payment for the new amount exists.
    /// </summary>
    private PaymentIntentDto ReplayOrConflict(PaymentIntent existing, CreatePaymentIntentRequestDto request)
    {
        var sameOrder = string.Equals(
            string.IsNullOrWhiteSpace(existing.MerchantOrderId) ? null : existing.MerchantOrderId.Trim(),
            string.IsNullOrWhiteSpace(request.MerchantOrderId) ? null : request.MerchantOrderId.Trim(),
            StringComparison.Ordinal);

        if (existing.Amount != request.Amount ||
            !string.Equals(existing.Currency, request.Currency, StringComparison.OrdinalIgnoreCase) ||
            !sameOrder)
        {
            throw new DomainException(
                StatusCodes.Status409Conflict,
                "intent.idempotency_conflict",
                "This idempotency key was already used for a different payment (amount, currency or order). Use a new key for a new payment.");
        }

        return MapToDto(existing);
    }

    private IProviderAdapter ResolveAdapter(string providerCode)
    {
        var normalized = (providerCode ?? string.Empty).Trim().ToUpperInvariant();
        var targetCode = normalized switch
        {
            "CBE" => "CBEBIRR",
            "CBEBIRR" => "CBEBIRR",
            "MPESA" => "MPESA",
            "TELEBIRR" => "TELEBIRR",
            "AWASH" or "AMHARA" or "BANK" => "AWASH",
            "CARD" or "VISA" or "MASTERCARD" or "CYBERSOURCE" => "CYBERSOURCE",
            _ => normalized
        };

        var adapter = _adapters.FirstOrDefault(a =>
            a.ProviderCode.Equals(targetCode, StringComparison.OrdinalIgnoreCase));

        if (adapter == null)
            throw new DomainException(StatusCodes.Status400BadRequest, "provider.unsupported", $"Provider adapter '{providerCode}' is not supported.");

        return adapter;
    }

    private async Task<Guid?> EnsureCustomerAsync(
        Guid merchantId,
        string? name,
        string? email,
        string? phone,
        CancellationToken cancellationToken)
    {
        var normalizedName = string.IsNullOrWhiteSpace(name) ? null : name.Trim();
        var normalizedEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();
        var normalizedPhone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

        if (normalizedName is null && normalizedEmail is null && normalizedPhone is null)
        {
            return null;
        }

        Customer? existing = null;
        if (normalizedEmail is not null)
        {
            existing = await _dbContext.Customers.FirstOrDefaultAsync(
                c => c.MerchantId == merchantId && c.DeletedAt == null && c.Email == normalizedEmail,
                cancellationToken);
        }

        if (existing is null && normalizedPhone is not null)
        {
            existing = await _dbContext.Customers.FirstOrDefaultAsync(
                c => c.MerchantId == merchantId && c.DeletedAt == null && c.Phone == normalizedPhone,
                cancellationToken);
        }

        if (existing is not null)
        {
            if (string.IsNullOrWhiteSpace(existing.Name) && normalizedName is not null)
            {
                existing.Name = normalizedName;
            }

            if (string.IsNullOrWhiteSpace(existing.Email) && normalizedEmail is not null)
            {
                existing.Email = normalizedEmail;
            }

            if (string.IsNullOrWhiteSpace(existing.Phone) && normalizedPhone is not null)
            {
                existing.Phone = normalizedPhone;
            }

            return existing.Id;
        }

        var customer = new Customer
        {
            MerchantId = merchantId,
            Name = normalizedName,
            Email = normalizedEmail,
            Phone = normalizedPhone
        };
        _dbContext.Customers.Add(customer);
        return customer.Id;
    }

    private static (string? Name, string? Email, string? Phone) ParseCustomerMetadata(string? metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata) || metadata == "{}")
        {
            return (null, null, null);
        }

        try
        {
            using var doc = JsonDocument.Parse(metadata);
            var root = doc.RootElement;
            string? Read(params string[] keys)
            {
                foreach (var key in keys)
                {
                    if (root.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String)
                    {
                        var text = value.GetString();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            return text;
                        }
                    }
                }

                return null;
            }

            return (
                Read("CustomerName", "customerName"),
                Read("CustomerEmail", "customerEmail", "email"),
                Read("CustomerPhone", "customerPhone", "phone", "msisdn"));
        }
        catch
        {
            return (null, null, null);
        }
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>
    /// CHK-01-T04: attaches the signed merchant return URL once the payment
    /// reached a terminal outcome. Signing failures never break the response —
    /// the DTO simply carries no SignedReturnUrl (frontend keeps its fallback).
    /// </summary>
    private static readonly HashSet<string> TerminalReturnStatuses = new(StringComparer.OrdinalIgnoreCase)
    { "succeeded", "failed", "expired", "refunded", "partially_refunded", "cancelled", "canceled" };

    /// <summary>Exposed for tests: statuses that get a signed return URL.</summary>
    public static IReadOnlySet<string> TerminalStatusesForReturn => TerminalReturnStatuses;

    private PaymentIntentDto WithSignedReturnUrl(PaymentIntent intent, PaymentIntentDto dto)
    {
        if (string.IsNullOrWhiteSpace(intent.ReturnUrl) || !TerminalReturnStatuses.Contains(intent.Status))
            return dto;

        try
        {
            var secret = ReturnSignatureService.ResolveSigningSecret(intent, _envContext);
            var signed = _returnSignatureService.BuildSignedReturnUrl(
                intent.Id, intent.Status, intent.ReturnUrl, secret);

            if (signed is not null)
                return dto with { SignedReturnUrl = signed };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to build signed return URL for intent {IntentId}", intent.Id);
        }

        return dto;
    }

    private static PaymentIntentDto MapToDto(PaymentIntent intent)
    {
        string? customerName = null;
        string? customerPhone = null;
        string? customerEmail = null;
        string? merchantName = null;
        string? logoUrl = null;
        string? primaryColor = null;
        string? accentColor = null;
        string? supportEmail = null;
        string? supportPhone = null;

        if (!string.IsNullOrWhiteSpace(intent.Metadata) && intent.Metadata != "{}")
        {
            try
            {
                using var doc = JsonDocument.Parse(intent.Metadata);
                var root = doc.RootElement;
                if (root.TryGetProperty("CustomerName", out var cn)) customerName = cn.GetString();
                if (root.TryGetProperty("CustomerPhone", out var cp)) customerPhone = cp.GetString();
                if (root.TryGetProperty("CustomerEmail", out var ce)) customerEmail = ce.GetString();
                if (root.TryGetProperty("MerchantName", out var mn)) merchantName = mn.GetString();
                if (root.TryGetProperty("LogoUrl", out var lu)) logoUrl = lu.GetString();
                if (root.TryGetProperty("PrimaryColor", out var pc)) primaryColor = pc.GetString();
                if (root.TryGetProperty("AccentColor", out var ac)) accentColor = ac.GetString();
                if (root.TryGetProperty("SupportEmail", out var se)) supportEmail = se.GetString();
                if (root.TryGetProperty("SupportPhone", out var sp)) supportPhone = sp.GetString();
            }
            catch
            {
                // ignore parsing error
            }
        }

        var resolvedBusinessName = !string.IsNullOrWhiteSpace(merchantName)
            ? merchantName
            : (!string.IsNullOrWhiteSpace(intent.Description) ? intent.Description : "Verified AllTech Merchant");

        var branding = new MerchantBrandingDto
        {
            BusinessName = resolvedBusinessName,
            LogoUrl = logoUrl ?? "/AllTech-logo.png",
            PrimaryColor = primaryColor ?? "#0088cc",
            AccentColor = accentColor ?? "#005580",
            SupportEmail = supportEmail ?? "support@alltech.et",
            SupportPhone = supportPhone ?? "+251911000000",
            IsVerified = true
        };

        var checkoutBaseUrl = Environment.GetEnvironmentVariable("AllTech_CHECKOUT_URL") ?? "http://localhost:7074";

        return new PaymentIntentDto
        {
            IsSandbox = IsSandboxIntent(intent),
            Id = intent.Id,
            MerchantId = intent.MerchantId,
            MerchantOrderId = intent.MerchantOrderId,
            OrderReference = intent.MerchantOrderId ?? intent.Id.ToString()[..8].ToUpperInvariant(),
            Title = intent.Description ?? resolvedBusinessName,
            Description = intent.Description,
            Amount = intent.Amount,
            AmountMinorUnits = intent.Amount,
            Currency = intent.Currency,
            Status = intent.Status,
            ReturnUrl = intent.ReturnUrl,
            CheckoutUrl = $"{checkoutBaseUrl}/checkout/{CheckoutLinkCipher.Encrypt(intent.Id)}",
            CustomerName = customerName,
            CustomerPhone = customerPhone,
            CustomerEmail = customerEmail,
            MerchantName = resolvedBusinessName,
            Branding = branding,
            CreatedAtUtc = AsUtc(intent.CreatedAtUtc),
            ExpiresAt = AsUtc(intent.ExpiresAt),
            ExpiresAtUtc = AsUtc(intent.ExpiresAt)
        };
    }

    /// <summary>
    /// Marks a stored timestamp as UTC so it serializes with a trailing 'Z'. A value read back
    /// with Kind=Unspecified would serialize without a zone and browsers would parse it as local
    /// time, making a fresh checkout session look expired (or last hours too long).
    /// </summary>
    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? AsUtc(DateTime? value) => value.HasValue ? AsUtc(value.Value) : null;
}
