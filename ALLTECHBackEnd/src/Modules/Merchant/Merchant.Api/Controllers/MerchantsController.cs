using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
﻿using AllTech.Shared.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using AllTech.Shared.Routing;
using AllTech.Shared.Http;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;

namespace AllTech.Merchants.Api.Controllers;

[Route(ApiRoutes.Merchants)]
public class MerchantsController(
    IMerchantService merchantService,
    IBotProtectionService botProtectionService,
    IPaymentApiClient paymentApiClient,
    IRefundPolicyService refundPolicyService,
    ILogger<MerchantsController> logger) : BaseApiController
{
    /// <summary>
    /// Returns public bot protection configuration (Turnstile / reCAPTCHA sitekey and enabled state).
    /// </summary>
    [HttpGet("config/bot-protection")]
    [AllowAnonymous]
    public ActionResult<ApiResponse<BotProtectionConfigDto>> GetBotProtectionConfig()
    {
        return Ok(ApiResponse<BotProtectionConfigDto>.Ok(botProtectionService.GetConfig()));
    }

    /// <summary>
    /// Lists merchants from PostgreSQL through the service layer.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantDto>>>> List(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId;
        var merchants = await merchantService.ListAsync(userId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantDto>>.Ok(merchants));
    }

    /// <summary>
    /// Retrieves the authenticated merchant's current application and business profile.
    /// </summary>
    [HttpGet("me")]
    public async Task<ActionResult<ApiResponse<MerchantDto>>> GetCurrent(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<MerchantDto>.Fail("merchant.not_found", "Merchant not found."));
        }
        return Ok(ApiResponse<MerchantDto>.Ok(merchant));
    }

    /// <summary>
    /// Retrieves the authenticated merchant's live ledger balance via Payment service.
    /// </summary>
    [HttpGet("me/balance")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<PaymentLedgerBalanceDto>>> GetBalance(
        [FromQuery] string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentLedgerBalanceDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var balance = await paymentApiClient.GetMerchantBalanceAsync(merchant.Id, currency, cancellationToken);
        return Ok(ApiResponse<PaymentLedgerBalanceDto>.Ok(balance));
    }

    /// <summary>
    /// Retrieves the authenticated merchant's ledger entries via Payment service.
    /// </summary>
    [HttpGet("me/ledger/entries")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentLedgerEntryDto>>>> GetLedgerEntries(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<IReadOnlyList<PaymentLedgerEntryDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var entries = await paymentApiClient.GetMerchantEntriesAsync(merchant.Id, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PaymentLedgerEntryDto>>.Ok(entries));
    }

    /// <summary>
    /// Retrieves refunds issued for the authenticated merchant via Payment service.
    /// </summary>
    [HttpGet("me/refunds")]
    [RequiresPermission("merchant.refunds.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentRefundDto>>>> GetRefunds(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<IReadOnlyList<PaymentRefundDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var refunds = await paymentApiClient.GetRefundsForMerchantAsync(merchant.Id, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PaymentRefundDto>>.Ok(refunds));
    }

    /// <summary>
    /// Retrieves a paginated list of payment intents (transactions) for the authenticated merchant via Payment service.
    /// </summary>
    [HttpGet("me/transactions")]
    [RequiresPermission("merchant.transactions.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<PaymentIntentSummaryDto>>>> GetTransactions(
        [FromQuery] string? status,
        [FromQuery] DateTime? from,
        [FromQuery] DateTime? to,
        [FromQuery] string? search,
        [FromQuery] string? provider,
        [FromQuery] string? paymentMethod,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PagedResult<PaymentIntentSummaryDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.GetMerchantIntentsAsync(
            merchant.Id,
            status: status,
            from: from,
            to: to,
            search: search,
            page: page,
            pageSize: pageSize,
            provider: provider,
            paymentMethod: paymentMethod,
            sortBy: sortBy,
            sortDir: sortDir,
            ct: cancellationToken);
        return Ok(ApiResponse<PagedResult<PaymentIntentSummaryDto>>.Ok(result));
    }

    /// <summary>
    /// Retrieves a single payment intent (transaction) that belongs to the authenticated merchant.
    /// GET /api/v1/merchants/me/intents/{id}
    /// </summary>
    [HttpGet("me/intents/{id:guid}")]
    [RequiresPermission("merchant.transactions.view")]
    public async Task<ActionResult<ApiResponse<PaymentIntentLookupDto>>> GetIntent(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentIntentLookupDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var intent = await paymentApiClient.GetPaymentIntentAsync(id, cancellationToken);

        // A merchant may only read its own intents; another merchant's id must look like a miss.
        if (intent is null || intent.MerchantId != merchant.Id)
        {
            return NotFound(ApiResponse<PaymentIntentLookupDto>.Fail("payment.intent_not_found", $"Payment intent '{id}' was not found."));
        }

        return Ok(ApiResponse<PaymentIntentLookupDto>.Ok(intent));
    }

    /// <summary>
    /// Lists distinct customers that have transacted with the authenticated merchant via Payment service.
    /// GET /api/v1/merchants/me/customers
    /// </summary>
    [HttpGet("me/customers")]
    [RequiresPermission("merchant.customers.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<MerchantCustomerListItemDto>>>> GetCustomers(
        [FromQuery] string? search,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDir,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PagedResult<MerchantCustomerListItemDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.GetMerchantCustomersAsync(
            merchant.Id, search, sortBy, sortDir, page, pageSize, cancellationToken);
        return Ok(ApiResponse<PagedResult<MerchantCustomerListItemDto>>.Ok(result));
    }

    /// <summary>
    /// Enables real-time verification of transactions directly from external providers (Telebirr, CBE Birr, M-Pesa).
    /// Payment Engine pings the live external bank/wallet rail, retrieves true payment outcome, and transitions the state machine.
    /// GET /api/v1/merchants/me/payments/{refOrId}/status
    /// </summary>
    [HttpGet("me/payments/{refOrId}/status")]
    [RequiresPermission("merchant.transactions.view")]
    public async Task<ActionResult<ApiResponse<PaymentStatusInquiryDto>>> InquirePaymentStatus(
        string refOrId,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentStatusInquiryDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.InquirePaymentStatusAsync(merchant.Id, refOrId, cancellationToken);
        if (result is null)
        {
            return NotFound(ApiResponse<PaymentStatusInquiryDto>.Fail("payment.status_not_found", "Payment transaction status could not be retrieved."));
        }

        return Ok(ApiResponse<PaymentStatusInquiryDto>.Ok(result));
    }

    /// <summary>
    /// Issues a refund on a payment intent via Payment service.
    /// </summary>
    [HttpPost("me/intents/{id:guid}/refunds")]
    [RequiresPermission("merchant.refunds.request")]
    public async Task<ActionResult<ApiResponse<PaymentRefundDto>>> CreateRefund(
        Guid id,
        [FromBody] CreatePaymentRefundRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentRefundDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var refund = await paymentApiClient.CreateRefundAsync(id, request.Amount, request.Reason, cancellationToken);
        return Ok(ApiResponse<PaymentRefundDto>.Ok(refund));
    }

    /// <summary>
    /// Resends digital payment receipt for an intent via Payment service.
    /// </summary>
    [HttpPost("me/intents/{id:guid}/receipts/resend")]
    [RequiresPermission("merchant.refunds.view")]
    public async Task<ActionResult<ApiResponse<bool>>> ResendReceipt(
        Guid id,
        [FromBody] PaymentResendReceiptRequestDto? request = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<bool>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.ResendReceiptAsync(id, request?.OverridePhone, request?.OverrideEmail, cancellationToken);
        return Ok(ApiResponse<bool>.Ok(result));
    }

    /// <summary>
    /// Retrieves payout history for the authenticated merchant via Payment service.
    /// </summary>
    [HttpGet("me/payouts")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentPayoutDto>>>> GetPayouts(
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<IReadOnlyList<PaymentPayoutDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var payouts = await paymentApiClient.GetMerchantPayoutsAsync(merchant.Id, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PaymentPayoutDto>>.Ok(payouts));
    }

    /// <summary>
    /// Calculates merchant settleable funds up to a cutoff timestamp via Payment service.
    /// </summary>
    [HttpPost("me/settlements/calculate")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<PaymentSettlementCalculationDto>>> CalculateSettlement(
        [FromQuery] DateTime? cutoffTimeUtc = null,
        [FromQuery] string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentSettlementCalculationDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        // Values come straight from the Payment module; a Payment failure surfaces as an error
        // response instead of a zeroed settlement.
        var result = await paymentApiClient.CalculateSettlementAsync(merchant.Id, cutoffTimeUtc, currency, cancellationToken);

        return Ok(ApiResponse<PaymentSettlementCalculationDto>.Ok(result));
    }

    /// <summary>
    /// Initiates a payout disbursement request for the authenticated merchant via Payment service.
    /// </summary>
    [HttpPost("me/payouts")]
    [RequiresPermission("merchant.payouts.request", "merchant.settlement_account.manage")]
    public async Task<ActionResult<ApiResponse<PaymentPayoutDto>>> RequestPayout(
        [FromBody] CreateMerchantPayoutRequestDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        // Required: a repeated request with the same key is answered from the original payout, and a
        // captured request cannot be replayed with an altered amount.
        var key = idempotencyKey?.Trim();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 128)
        {
            return BadRequest(ApiResponse<PaymentPayoutDto>.Fail(
                "payout.idempotency_key_required",
                "Send an Idempotency-Key header (up to 128 characters) with each payout request."));
        }

        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentPayoutDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        if (string.IsNullOrWhiteSpace(request.Currency) ||
            string.IsNullOrWhiteSpace(request.DestinationType) ||
            string.IsNullOrWhiteSpace(request.DestinationRef))
        {
            return BadRequest(ApiResponse<PaymentPayoutDto>.Fail(
                "payout.invalid_destination",
                "Currency, destination type and destination reference are required for a payout request."));
        }

        var payout = await paymentApiClient.RequestPayoutAsync(
            merchant.Id,
            request.Amount,
            request.Currency,
            request.DestinationType,
            request.DestinationRef,
            request.Description,
            cancellationToken,
            key);

        return Ok(ApiResponse<PaymentPayoutDto>.Ok(payout));
    }

    /// <summary>
    /// Retrieves the merchant business status at a glance (MER-01-T05):
    /// 1) Cards: today's sales, success rate, pending, balance
    /// 2) 7/30-day trend chart
    /// 3) Latest transactions
    /// 4) Alert strip (fraud, webhook failing)
    /// Scoped by tenant claim with 30s cache.
    /// </summary>
    [HttpGet("dashboard")]
    [HttpGet("/merchant/dashboard")]
    public async Task<ActionResult<ApiResponse<MerchantDashboardResponse>>> GetDashboard(
        [FromServices] IMerchantDashboardService dashboardService,
        CancellationToken cancellationToken)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var dashboard = await dashboardService.GetDashboardAsync(tenantUserId, cancellationToken);
        return Ok(ApiResponse<MerchantDashboardResponse>.Ok(dashboard));
    }

    /// <summary>
    /// Creates initial merchant account and draft application during registration.
    /// </summary>
    [HttpPost("apply")]
    [AllowAnonymous]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<MerchantDto>>> Apply(
        [FromBody] ApplyMerchantRequest request,
        CancellationToken cancellationToken)
    {
        //await botProtectionService.ValidateTokenAsync(request.CaptchaToken, RemoteIpAddress, cancellationToken);
        var result = await merchantService.ApplyAsync(request, cancellationToken);
        return Ok(ApiResponse<MerchantDto>.Ok(result));
    }

    [HttpPut("me/application")]
    public async Task<ActionResult<ApiResponse<MerchantDto>>> UpdateApplication(
        [FromBody] UpdateMerchantApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantService.UpdateApplicationAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<MerchantDto>.Ok(result));
    }

    /// <summary>
    /// Updates operational and contact fields (TradingName, SupportPhone, SupportEmail, Address, Website)
    /// without resetting or invalidating the merchant's KYC compliance status.
    /// </summary>
    [HttpPatch("me/contact-info")]
    [RequiresPermission("merchant.settings.manage")]
    public async Task<ActionResult<ApiResponse<MerchantDto>>> UpdateContactInfo(
        [FromBody] UpdateMerchantContactRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var email = CurrentActor?.Email;
        var result = await merchantService.UpdateContactInfoAsync(userId, email, RemoteIpAddress, request, cancellationToken);
        return Ok(ApiResponse<MerchantDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves chronological change history and audit trail for the authenticated merchant.
    /// </summary>
    [HttpGet("me/audit-logs")]
    public async Task<ActionResult<ApiResponse<PagedResult<MerchantAuditLogDto>>>> GetAuditLogs(
        [FromQuery] int page = 1,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantService.GetAuditLogsAsync(userId, page, cancellationToken);
        return Ok(ApiResponse<PagedResult<MerchantAuditLogDto>>.Ok(result));
    }

    /// <summary>
    /// Retrieves the merchant's localization (language, timezone, date format) and notification event matrix preferences.
    /// </summary>
    [HttpGet("me/preferences")]
    public async Task<ActionResult<ApiResponse<MerchantPreferencesDto>>> GetPreferences(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var preferences = await merchantService.GetPreferencesAsync(userId, cancellationToken);
        return Ok(ApiResponse<MerchantPreferencesDto>.Ok(preferences));
    }

    /// <summary>
    /// Updates localization, payment checkout rules, recipient alert contact details, and per-event Email/SMS notification settings.
    /// </summary>
    [HttpPut("me/preferences")]
    [RequiresPermission("merchant.settings.manage")]
    public async Task<ActionResult<ApiResponse<MerchantPreferencesDto>>> UpdatePreferences(
        [FromBody] MerchantPreferencesDto request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var updated = await merchantService.UpdatePreferencesAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<MerchantPreferencesDto>.Ok(updated));
    }

    /// <summary>
    /// Sends a real-time verification test ping to a callback or return URL.
    /// </summary>
    [HttpPost("me/preferences/test-ping")]
    public async Task<ActionResult<ApiResponse<PingTestResultDto>>> TestPing(
        [FromBody] TestPingRequest request,
        CancellationToken cancellationToken)
    {
        var result = await merchantService.TestPingUrlAsync(request.Url, request.HttpMethod ?? "POST", cancellationToken);
        return Ok(ApiResponse<PingTestResultDto>.Ok(result));
    }

    /// <summary>
    /// Performs an on-demand provider inquiry to verify and resolve a pending payment transaction.
    /// </summary>
    [HttpPost("me/transactions/{id}/inquire")]
    [HttpPost("me/intents/{id}/inquire")]
    public async Task<ActionResult<ApiResponse<TransactionInquiryResponseDto>>> InquireTransaction(
        string id,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await merchantService.InquireTransactionAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<TransactionInquiryResponseDto>.Ok(result));
    }


    /// <summary>
    /// MER-02-T05: Processes self-service refund with RefundPolicy checks (eligibility, inside 90-day window, amount within balance, velocity limits).
    /// </summary>
    [HttpPost("refunds")]
    [HttpPost("/merchant/refunds")]
    [HttpPost("me/refunds")]
    [RequiresPermission("merchant.refunds.request")]
    [EnableRateLimiting("AllTech-sensitive")]
    public async Task<ActionResult<ApiResponse<PaymentRefundDto>>> RequestRefund(
        [FromBody] MerchantRefundRequestDto request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentRefundDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        // 1. Enforce Fraud Velocity Limit
        await refundPolicyService.EnforceVelocityLimitAsync(merchant.Id, cancellationToken);

        // 2. Evaluate Eligibility Policy (Paid, 90-day window, balance)
        var eligibility = await refundPolicyService.EvaluateEligibilityAsync(
            merchant.Id, request.TransactionRef, request.AmountMinorUnits, cancellationToken);

        if (!eligibility.IsEligible)
        {
            var firstError = eligibility.Errors.FirstOrDefault() ?? "Refund eligibility criteria not met.";
            return BadRequest(ApiResponse<PaymentRefundDto>.Fail("refund.ineligible", firstError));
        }

        // 3. Resolve Intent ID
        Guid intentId;
        if (Guid.TryParse(request.TransactionRef.Trim(), out var parsedGuid))
        {
            intentId = parsedGuid;
        }
        else
        {
            var entries = await paymentApiClient.GetMerchantEntriesAsync(merchant.Id, limit: 100, cancellationToken);
            var match = entries.FirstOrDefault(e =>
                e.TransactionId.HasValue &&
                (e.TransactionId.Value.ToString().Equals(request.TransactionRef, StringComparison.OrdinalIgnoreCase) ||
                 $"TXN-{e.TransactionId.Value.ToString()[..8]}".Equals(request.TransactionRef, StringComparison.OrdinalIgnoreCase) ||
                 e.Id.ToString().Equals(request.TransactionRef, StringComparison.OrdinalIgnoreCase)));

            intentId = match?.TransactionId ?? throw new DomainException(404, "transaction.not_found", $"Transaction '{request.TransactionRef}' not found.");
        }

        // 4. Delegate Financial Execution to Payment Engine
        var refund = await paymentApiClient.CreateRefundAsync(
            intentId, request.AmountMinorUnits, request.Reason, cancellationToken);

        // 5. Record velocity timestamp
        await refundPolicyService.RecordSuccessfulRefundVelocityAsync(merchant.Id, cancellationToken);

        // 6. Trigger digital receipt notification (a receipt failure must not undo a completed refund)
        try
        {
            await paymentApiClient.ResendReceiptAsync(intentId, null, null, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Refund for intent {IntentId} succeeded but the receipt notification failed", intentId);
        }

        return Ok(ApiResponse<PaymentRefundDto>.Ok(refund));
    }

    /// <summary>
    /// MER-02-T05: Evaluates refund eligibility before submission.
    /// </summary>
    [HttpGet("me/refunds/eligibility")]
    [RequiresPermission("merchant.refunds.view")]
    public async Task<ActionResult<ApiResponse<RefundEligibilityResultDto>>> CheckRefundEligibility(
        [FromQuery] string transactionRef,
        [FromQuery] long amountMinorUnits,
        CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<RefundEligibilityResultDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await refundPolicyService.EvaluateEligibilityAsync(
            merchant.Id, transactionRef, amountMinorUnits, cancellationToken);

        return Ok(ApiResponse<RefundEligibilityResultDto>.Ok(result));
    }

    /// <summary>
    /// Returns paginated disputed or fraud-flagged transactions (risk cases) for the authenticated merchant.
    /// Supports pagination. Scoped to the authenticated merchant.
    /// GET /api/v1/merchants/me/risk/cases
    /// </summary>
    [HttpGet("me/risk/cases")]
    [RequiresPermission("merchant.transactions.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<PaymentRiskCaseDto>>>> GetRiskCases(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PagedResult<PaymentRiskCaseDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.GetMerchantRiskCasesAsync(merchant.Id, page, pageSize, cancellationToken);
        return Ok(ApiResponse<PagedResult<PaymentRiskCaseDto>>.Ok(result));
    }

    /// <summary>
    /// Accepts merchant representment evidence document uploads within dispute SLA windows.
    /// POST /api/v1/merchants/me/risk/cases/{caseId}/evidence
    /// </summary>
    [HttpPost("me/risk/cases/{caseId:guid}/evidence")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [RequiresPermission("merchant.transactions.view")]
    public async Task<ActionResult<ApiResponse<PaymentRiskEvidenceDto>>> SubmitRiskCaseEvidence(
        Guid caseId,
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        if (file == null || file.Length == 0)
        {
            return BadRequest(ApiResponse<PaymentRiskEvidenceDto>.Fail("evidence.file_required", "An evidence file is required."));
        }

        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentRiskEvidenceDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        await using var stream = file.OpenReadStream();
        var evidence = await paymentApiClient.SubmitRiskCaseEvidenceAsync(
            caseId,
            merchant.Id,
            stream,
            file.FileName,
            file.ContentType,
            cancellationToken);

        return Ok(ApiResponse<PaymentRiskEvidenceDto>.Ok(evidence));
    }

    /// <summary>
    /// Returns official recorded settlement batches generated by the nightly settlement calculation job.
    /// Supports pagination. Scoped to the authenticated merchant.
    /// </summary>
    [HttpGet("me/settlements/batches")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<PaymentSettlementBatchDto>>>> GetSettlementBatches(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PagedResult<PaymentSettlementBatchDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var result = await paymentApiClient.GetSettlementBatchesAsync(merchant.Id, page, pageSize, cancellationToken);
        return Ok(ApiResponse<PagedResult<PaymentSettlementBatchDto>>.Ok(result));
    }

    /// <summary>
    /// MER-02-T06: Read-only tenant-isolated settlement view showing available & pending balance,
    /// settlement batch history (period, gross, fees, net) and payout status.
    /// </summary>
    [HttpGet("settlements")]
    [HttpGet("/merchant/settlements")]
    [HttpGet("me/settlements")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<ActionResult<ApiResponse<MerchantSettlementViewDto>>> GetSettlements(
        [FromQuery] string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<MerchantSettlementViewDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        // 1. Live balance, calculated settlement and recorded batches — all read from the Payment module.
        var balance = await paymentApiClient.GetMerchantBalanceAsync(merchant.Id, currency, cancellationToken);
        var settlementCalc = await paymentApiClient.CalculateSettlementAsync(merchant.Id, null, currency, cancellationToken);
        var externalBatches = await paymentApiClient.GetSettlementBatchesAsync(merchant.Id, page: 1, pageSize: 50, cancellationToken);

        // The Payment settlements API does not return a batch status, payout destination or bank
        // reference yet, so those fields are reported as unknown instead of being invented.
        var batchesList = (externalBatches.Items ?? Array.Empty<PaymentSettlementBatchDto>())
            .Select(b => new MerchantSettlementBatchDto(
                b.BatchReference,
                $"{b.PeriodStartUtc:dd MMM yyyy} - {b.PeriodEndUtc:dd MMM yyyy}",
                b.CreatedAtUtc,
                b.ItemCount,
                b.GrossAmountMinorUnits,
                b.FeeAmountMinorUnits,
                b.NetAmountMinorUnits,
                Status: null,
                Destination: null,
                BankReference: null))
            .ToList();

        var view = new MerchantSettlementViewDto(
            balance.AvailableBalance,
            settlementCalc.TotalPayoutsPending,
            settlementCalc.SettleableBalance,
            settlementCalc.GrossSettledVolume,
            balance.Currency,
            Schedule: null,
            NextPayoutDate: null,
            batchesList);

        return Ok(ApiResponse<MerchantSettlementViewDto>.Ok(view));
    }

    /// <summary>
    /// MER-02-T06: Statement download (CSV / HTML-Printable PDF format).
    /// </summary>
    [HttpGet("settlements/statement/download")]
    [HttpGet("/merchant/settlements/statement/download")]
    [HttpGet("me/settlements/statement/download")]
    [RequiresPermission("merchant.settlements.view")]
    public async Task<IActionResult> DownloadSettlementStatement(
        [FromQuery] string currency = "ETB",
        [FromQuery] string format = "csv",
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var merchant = await merchantService.GetCurrentAsync(userId, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<object>.Fail("merchant.not_found", "Merchant not found."));
        }

        var settlementsResponse = await GetSettlements(currency, cancellationToken);
        var viewData = (settlementsResponse.Result as OkObjectResult)?.Value as ApiResponse<MerchantSettlementViewDto>;
        if (viewData?.Data is null)
        {
            return NotFound(ApiResponse<object>.Fail("settlement.view_unavailable", "Settlement data could not be loaded for this merchant."));
        }

        var batches = viewData.Data.Batches;
        if (from.HasValue)
        {
            batches = batches.Where(b => b.DisbursedAtUtc >= from.Value).ToList();
        }
        if (to.HasValue)
        {
            batches = batches.Where(b => b.DisbursedAtUtc <= to.Value).ToList();
        }
        currency = viewData.Data.Currency;

        if (string.Equals(format, "pdf", StringComparison.OrdinalIgnoreCase))
        {
            var html = GenerateStatementHtml(merchant, viewData.Data, batches, currency);
            var bytes = System.Text.Encoding.UTF8.GetBytes(html);
            return File(bytes, "text/html", $"settlement-statement-{merchant.Id}-{DateTime.UtcNow:yyyyMMdd}.html");
        }

        // CSV format
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Batch Reference,Period,Disbursed On,Transactions Count,Gross Amount ({currency}),Platform Fee ({currency}),Net Payout ({currency}),Destination,Bank Reference,Status");
        foreach (var b in batches)
        {
            sb.AppendLine($"{b.BatchReference},{b.Period},{b.DisbursedAtUtc:yyyy-MM-dd HH:mm},{b.TransactionsCount},{(b.GrossAmountMinorUnits / 100.0):F2},{(b.FeeAmountMinorUnits / 100.0):F2},{(b.NetAmountMinorUnits / 100.0):F2},{b.Destination},{b.BankReference},{b.Status}");
        }

        var csvBytes = System.Text.Encoding.UTF8.GetBytes(sb.ToString());
        return File(csvBytes, "text/csv", $"settlement-statement-{merchant.Id}-{DateTime.UtcNow:yyyyMMdd}.csv");
    }

    private static string GenerateStatementHtml(
        MerchantDto merchant,
        MerchantSettlementViewDto view,
        IReadOnlyList<MerchantSettlementBatchDto> batches,
        string currency)
    {
        var rows = string.Join("", batches.Select(b =>
            $"<tr><td>{b.BatchReference}</td><td>{b.Period}</td><td>{b.DisbursedAtUtc:yyyy-MM-dd HH:mm}</td><td style=\"text-align:right\">{(b.GrossAmountMinorUnits / 100.0):N2}</td><td style=\"text-align:right\">{(b.FeeAmountMinorUnits / 100.0):N2}</td><td style=\"text-align:right\"><b>{(b.NetAmountMinorUnits / 100.0):N2}</b></td><td>{b.Status}</td></tr>"));

        return $@"<!DOCTYPE html>
<html>
<head>
<meta charset=""utf-8""/>
<title>AllTech Settlement Reconciliation Statement</title>
<style>
body {{ font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; margin: 40px; color: #1e293b; }}
.header {{ display: flex; justify-content: space-between; border-bottom: 2px solid #2563eb; padding-bottom: 20px; }}
.summary {{ display: grid; grid-template-columns: repeat(4, 1fr); gap: 15px; margin: 25px 0; }}
.card {{ background: #f8fafc; border: 1px solid #e2e8f0; border-radius: 8px; padding: 15px; }}
.card-val {{ font-size: 1.4rem; font-weight: bold; color: #0f172a; margin-top: 5px; }}
table {{ width: 100%; border-collapse: collapse; margin-top: 20px; }}
th, td {{ border: 1px solid #cbd5e1; padding: 10px; font-size: 0.9rem; }}
th {{ background: #f1f5f9; text-align: left; }}
@media print {{ body {{ margin: 0; }} button {{ display: none; }} }}
</style>
</head>
<body onload=""window.print()"">
<div class=""header"">
  <div>
    <h1 style=""margin:0;color:#2563eb;"">AllTech</h1>
    <p style=""margin:5px 0 0 0;color:#64748b;"">Settlement & Payout Reconciliation Statement</p>
  </div>
  <div style=""text-align:right"">
    <h3 style=""margin:0;"">{merchant.LegalName}</h3>
    <p style=""margin:3px 0;font-size:0.85rem;color:#64748b;"">TIN: {merchant.Tin ?? "N/A"}</p>
    <p style=""margin:3px 0;font-size:0.85rem;color:#64748b;"">Generated: {DateTime.UtcNow:dd MMM yyyy HH:mm} UTC</p>
  </div>
</div>
<div class=""summary"">
  <div class=""card""><div>Available Balance</div><div class=""card-val"">{currency} {(view.AvailableBalanceMinorUnits / 100.0):N2}</div></div>
  <div class=""card""><div>Pending Settlement</div><div class=""card-val"">{currency} {(view.PendingBalanceMinorUnits / 100.0):N2}</div></div>
  <div class=""card""><div>Total Settled Volume</div><div class=""card-val"">{currency} {(view.TotalSettledMinorUnits / 100.0):N2}</div></div>
  <div class=""card""><div>Payout Schedule</div><div class=""card-val"" style=""font-size:1.1rem"">{view.Schedule ?? "Not provided by the payment service"}</div></div>
</div>
<h3>Settlement Batch History</h3>
<table>
<thead>
<tr><th>Batch Ref</th><th>Period</th><th>Disbursed On</th><th style=""text-align:right"">Gross ({currency})</th><th style=""text-align:right"">Fees ({currency})</th><th style=""text-align:right"">Net ({currency})</th><th>Status</th></tr>
</thead>
<tbody>
{rows}
</tbody>
</table>
</body>
</html>";
    }
}
