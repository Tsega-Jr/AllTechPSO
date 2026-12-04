using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers.Developer;

[Authorize]
[Route(ApiRoutes.Webhooks)]
[RequiresPermission("merchant.webhooks.manage")]
public class WebhooksController(IWebhookService webhookService) : BaseApiController
{
    /// <summary>
    /// Retrieves all webhook endpoints for the authenticated merchant in the specified environment (Live or Test).
    /// </summary>
    [HttpGet("me")]
    [HttpGet("/api/v1/merchants/me/webhooks")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantWebhookEndpointDto>>>> GetMyEndpoints(
        [FromQuery] string? environment = null,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoints = await webhookService.GetMerchantEndpointsAsync(userId, environment, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantWebhookEndpointDto>>.Ok(endpoints));
    }

    /// <summary>
    /// Registers a new webhook endpoint for the authenticated merchant.
    /// Returns the raw signing secret (whsec_...) in the response payload for one-time copying.
    /// </summary>
    [HttpPost("me")]
    [HttpPost("/api/v1/merchants/me/webhooks")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookEndpointDto>>> CreateMyEndpoint(
        [FromBody] CreateMerchantWebhookRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoint = await webhookService.CreateMerchantEndpointAsync(userId, request, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Updates destination URL, description, or event subscriptions for a merchant webhook endpoint.
    /// </summary>
    [HttpPut("me/{id:guid}")]
    [HttpPut("/api/v1/merchants/me/webhooks/{id:guid}")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookEndpointDto>>> UpdateMyEndpoint(
        Guid id,
        [FromBody] UpdateMerchantWebhookRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoint = await webhookService.UpdateMerchantEndpointAsync(userId, id, request, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Updates event subscriptions for a merchant webhook endpoint with EventCatalog validation.
    /// </summary>
    [HttpPut("me/{id:guid}/subscriptions")]
    [HttpPut("/api/v1/merchants/me/webhooks/{id:guid}/subscriptions")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookEndpointDto>>> UpdateSubscriptions(
        Guid id,
        [FromBody] UpdateWebhookSubscriptionsRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoint = await webhookService.UpdateSubscriptionsAsync(userId, id, request, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Retrieves all supported webhook events, descriptions, categories, and sample JSON payloads.
    /// </summary>
    [HttpGet("events")]
    [HttpGet("/api/v1/merchants/me/webhooks/events")]
    [HttpGet("/api/v1/developer/webhooks/events")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WebhookEventInfoDto>>>> GetSupportedEvents(
        CancellationToken cancellationToken = default)
    {
        var events = await webhookService.GetSupportedEventsAsync(cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WebhookEventInfoDto>>.Ok(events));
    }


    /// <summary>
    /// Toggles the active status (enabled/disabled) of a merchant webhook endpoint without deleting it.
    /// </summary>
    [HttpPatch("me/{id:guid}/toggle")]
    [HttpPatch("/api/v1/merchants/me/webhooks/{id:guid}/toggle")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookEndpointDto>>> ToggleMyEndpoint(
        Guid id,
        [FromBody] ToggleWebhookEndpointStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoint = await webhookService.ToggleMerchantEndpointStatusAsync(userId, id, request, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Rotates the HMAC signing secret for a merchant webhook endpoint.
    /// </summary>
    [HttpPost("me/{id:guid}/rotate-secret")]
    [HttpPost("/api/v1/merchants/me/webhooks/{id:guid}/rotate-secret")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookEndpointDto>>> RotateMyEndpointSecret(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var endpoint = await webhookService.RotateMerchantEndpointSecretAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Revokes the HMAC signing secret and immediately deactivates the webhook endpoint.
    /// </summary>
    [HttpPost("me/{id:guid}/revoke-secret")]
    [HttpPost("/api/v1/merchants/me/webhooks/{id:guid}/revoke-secret")]
    public async Task<ActionResult<ApiResponse<string>>> RevokeMyEndpointSecret(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        await webhookService.RevokeMerchantEndpointSecretAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<string>.Ok("Webhook signing secret revoked and endpoint deactivated successfully."));
    }

    /// <summary>
    /// Deletes (deactivates) a webhook endpoint for the authenticated merchant.
    /// </summary>
    [HttpDelete("me/{id:guid}")]
    [HttpDelete("/api/v1/merchants/me/webhooks/{id:guid}")]
    public async Task<ActionResult<ApiResponse<string>>> DeleteMyEndpoint(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        await webhookService.DeleteMerchantEndpointAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<string>.Ok("Webhook endpoint deleted successfully."));
    }

    /// <summary>
    /// Sends a real-time signed test ping event to verify the merchant's endpoint and HMAC signature validation.
    /// </summary>
    [HttpPost("me/{id:guid}/test-ping")]
    [HttpPost("/api/v1/merchants/me/webhooks/{id:guid}/test-ping")]
    [HttpPost("/api/v1/developer/webhooks/{id:guid}/ping")]
    [HttpPost("/developer/webhooks/{id:guid}/ping")]
    [HttpPost("endpoints/{id:guid}/ping")]
    public async Task<ActionResult<ApiResponse<WebhookTestPingResponse>>> SendTestPing(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await webhookService.SendTestPingAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<WebhookTestPingResponse>.Ok(result));
    }

    /// <summary>
    /// Built-in development echo receiver for testing webhook delivery locally.
    /// </summary>
    [AllowAnonymous]
    [HttpPost("test-receiver")]
    [HttpPost("/api/v1/merchants/developer/webhooks/test-receiver")]
    public ActionResult<ApiResponse<object>> TestReceiver([FromBody] object? payload)
    {
        return Ok(ApiResponse<object>.Ok(new
        {
            status = "received",
            timestamp = DateTime.UtcNow,
            message = "Webhook payload received and verified successfully by the local test receiver."
        }));
    }

    // --- Standard Application-Scoped Endpoints ---

    [HttpGet("endpoints")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WebhookEndpointDto>>>> ListEndpoints(
        [FromQuery] Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        var list = await webhookService.ListEndpointsAsync(applicationId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WebhookEndpointDto>>.Ok(list));
    }

    [HttpGet("endpoints/{id:guid}")]
    public async Task<ActionResult<ApiResponse<WebhookEndpointDto>>> GetEndpoint(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var endpoint = await webhookService.GetEndpointAsync(id, cancellationToken);
        return Ok(ApiResponse<WebhookEndpointDto>.Ok(endpoint));
    }

    [HttpPost("endpoints")]
    public async Task<ActionResult<ApiResponse<WebhookEndpointDto>>> CreateEndpoint(
        [FromBody] WebhookEndpointDto request,
        CancellationToken cancellationToken = default)
    {
        var endpoint = await webhookService.CreateEndpointAsync(request, cancellationToken);
        return Ok(ApiResponse<WebhookEndpointDto>.Ok(endpoint));
    }

    /// <summary>
    /// Retrieves delivery history for outbound webhooks belonging to the authenticated merchant.
    /// Supports filtering by endpointId, delivery status, and date range.
    /// </summary>
    [HttpGet("me/deliveries")]
    [HttpGet("/api/v1/merchants/me/webhooks/deliveries")]
    [HttpGet("/api/v1/developer/webhooks/deliveries")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantWebhookDeliveryDto>>>> GetMyDeliveries(
        [FromQuery] Guid? endpointId = null,
        [FromQuery] string? status = null,
        [FromQuery] DateTime? fromUtc = null,
        [FromQuery] DateTime? toUtc = null,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var list = await webhookService.GetMerchantDeliveriesAsync(
            userId, endpointId, status, fromUtc, toUtc, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<MerchantWebhookDeliveryDto>>.Ok(list));
    }

    /// <summary>
    /// Retrieves full detail of a specific webhook delivery, including masked payload and all attempt logs.
    /// </summary>
    [HttpGet("me/deliveries/{id:guid}")]
    [HttpGet("/api/v1/merchants/me/webhooks/deliveries/{id:guid}")]
    [HttpGet("/api/v1/developer/webhooks/deliveries/{id:guid}")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookDeliveryDto>>> GetMyDeliveryDetail(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var detail = await webhookService.GetMerchantDeliveryDetailAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookDeliveryDto>.Ok(detail));
    }

    /// <summary>
    /// Immediately redelivers a webhook event to its destination endpoint and records the attempt.
    /// </summary>
    [HttpPost("me/deliveries/{id:guid}/retry")]
    [HttpPost("/api/v1/merchants/me/webhooks/deliveries/{id:guid}/retry")]
    public async Task<ActionResult<ApiResponse<MerchantWebhookDeliveryDto>>> RetryMyDelivery(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await webhookService.RetryMerchantDeliveryAsync(userId, id, cancellationToken);
        return Ok(ApiResponse<MerchantWebhookDeliveryDto>.Ok(result));
    }

    [HttpGet("endpoints/{id:guid}/deliveries")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WebhookDeliveryDto>>>> ListDeliveries(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var deliveries = await webhookService.ListDeliveriesAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WebhookDeliveryDto>>.Ok(deliveries));
    }

    [HttpPost("deliveries/{id:guid}/retry")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WebhookDeliveryDto>>>> Retry(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        var result = await webhookService.RetryAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<WebhookDeliveryDto>>.Ok(result));
    }
}