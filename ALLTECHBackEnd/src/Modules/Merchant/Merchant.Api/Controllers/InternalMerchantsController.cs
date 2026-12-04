using AllTech.Shared.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Security;

namespace AllTech.Merchants.Api.Controllers;

/// <summary>
/// Service-to-service internal integration endpoints consumed by Admin approval engine,
/// outbox dispatchers, and live metrics aggregation.
/// </summary>
[ApiController]
[AllowAnonymous]
public class InternalMerchantsController(
    IMerchantAdminService adminService,
    IMerchantService merchantService,
    IWebhookService webhookService,
    IConfiguration configuration,
    IHostEnvironment environment) : BaseApiController
{
    // Every route here changes or reveals merchant data for other AllTech modules only: callers must
    // send the service-to-service key (X-Internal-Key). The service ports must not rely on being private.
    private ActionResult? Reject() => InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) as ActionResult;

    /// <summary>
    /// Returns the signing secret of the merchant's active webhook endpoint for a callback URL.
    /// Secrets are never returned without the internal key. Route:
    /// GET /internal/v1/merchants/{merchantId}/webhook-signing-secret?url=...&amp;sandbox=true|false
    /// </summary>
    [HttpGet("/internal/v1/merchants/{merchantId:guid}/webhook-signing-secret")]
    public async Task<IActionResult> GetWebhookSigningSecret(
        Guid merchantId,
        [FromQuery] string url,
        [FromQuery] bool sandbox,
        CancellationToken cancellationToken)
    {
        var rejected = InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);
        if (rejected is not null)
        {
            return rejected;
        }

        var secret = await webhookService.ResolveActiveSigningSecretAsync(merchantId, url, sandbox, cancellationToken);
        if (string.IsNullOrWhiteSpace(secret))
        {
            return NotFound(ApiResponse<object>.Fail(
                "webhook.signing_secret_not_found",
                "No active webhook endpoint matches this callback URL."));
        }

        return Ok(ApiResponse<object>.Ok(new { secret }));
    }

    /// <summary>
    /// Service-to-service internal merchant profile and status lookup for checkout & payment validation.
    /// Route: GET /internal/v1/merchants/{id}
    /// </summary>
    [HttpGet("/internal/v1/merchants/{id:guid}")]
    public async Task<ActionResult<ApiResponse<MerchantDetailDto>>> GetMerchantInternal(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (Reject() is { } rejected)
        {
            return rejected;
        }

        var merchant = await merchantService.GetByIdAsync(id, cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<MerchantDetailDto>.Fail(
                "merchant.not_found",
                $"Merchant '{id}' was not found."));
        }

        return Ok(ApiResponse<MerchantDetailDto>.Ok(merchant));
    }

    /// <summary>
    /// Phase 3 (1): Live merchant counts and status metrics for Admin OwnerMetricsMode=live.
    /// Route: GET /internal/v1/metrics/merchants
    /// </summary>
    [HttpGet("/internal/v1/metrics/merchants")]
    public async Task<ActionResult<ApiResponse<InternalMerchantCountsDto>>> GetMetrics(CancellationToken cancellationToken)
    {
        if (Reject() is { } rejected)
        {
            return rejected;
        }

        var result = await adminService.GetInternalMetricsAsync(cancellationToken);
        return Ok(ApiResponse<InternalMerchantCountsDto>.Ok(result));
    }

    /// <summary>
    /// Phase 3 (2): Status changes (merchant.suspend / merchant.reinstate) dispatched from Admin approval workflows.
    /// Route: POST /internal/v1/merchants/{id}/status
    /// </summary>
    [HttpPost("/internal/v1/merchants/{id:guid}/status")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] InternalUpdateMerchantStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (Reject() is { } rejected)
        {
            return rejected;
        }

        var result = await adminService.UpdateStatusInternalAsync(id, request, cancellationToken);
        return Ok(new
        {
            ownerVersion = result.OwnerVersion,
            status = result.Status,
            merchantId = result.MerchantId,
            data = result.Data
        });
    }

    /// <summary>
    /// Phase 3 (3): Transaction limit increase (merchant.settings.increase_limit) dispatched from Admin approval workflows.
    /// Route: POST /internal/v1/merchants/{id}/settings
    /// </summary>
    [HttpPost("/internal/v1/merchants/{id:guid}/settings")]
    public async Task<IActionResult> UpdateSettings(
        Guid id,
        [FromBody] InternalUpdateMerchantSettingsRequest request,
        CancellationToken cancellationToken)
    {
        if (Reject() is { } rejected)
        {
            return rejected;
        }

        var result = await adminService.UpdateSettingsInternalAsync(id, request, cancellationToken);
        return Ok(new
        {
            ownerVersion = result.OwnerVersion,
            status = result.Status,
            merchantId = result.MerchantId,
            data = result.Data
        });
    }

    /// <summary>
    /// Phase 3 (4): Settlement account update (merchant.settlement_account.change) dispatched from Admin approval workflows.
    /// Route: POST /internal/v1/merchants/{id}/settlement-account
    /// </summary>
    [HttpPost("/internal/v1/merchants/{id:guid}/settlement-account")]
    public async Task<IActionResult> UpdateSettlementAccount(
        Guid id,
        [FromBody] InternalChangeSettlementAccountRequest request,
        CancellationToken cancellationToken)
    {
        if (Reject() is { } rejected)
        {
            return rejected;
        }

        var result = await adminService.ChangeSettlementAccountInternalAsync(id, request, cancellationToken);
        return Ok(new
        {
            ownerVersion = result.OwnerVersion,
            status = result.Status,
            merchantId = result.MerchantId,
            data = result.Data
        });
    }
}
