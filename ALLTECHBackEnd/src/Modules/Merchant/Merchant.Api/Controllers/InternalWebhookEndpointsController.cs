using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Security;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Api.Controllers;

/// <summary>
/// Lets the Payment module deliver events to the webhook endpoints a merchant registered on the
/// portal. The response contains signing secrets, so the route requires the internal API key
/// (X-Internal-Key) and is not exposed through the web gateway.
/// </summary>
[ApiController]
[AllowAnonymous]
public class InternalWebhookEndpointsController(
    IWebhookService webhookService,
    IConfiguration configuration,
    IHostEnvironment environment) : BaseApiController
{
    /// <summary>Route: GET /internal/v1/merchants/{id}/webhook-endpoints</summary>
    [HttpGet("/internal/v1/merchants/{id:guid}/webhook-endpoints")]
    public async Task<IActionResult> GetEndpoints(Guid id, CancellationToken cancellationToken)
    {
        var rejection = InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);
        if (rejection is not null)
        {
            return rejection;
        }

        var endpoints = await webhookService.GetEndpointsForDeliveryAsync(id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<InternalWebhookEndpointDto>>.Ok(endpoints));
    }

    /// <summary>
    /// Route: POST /internal/v1/api-keys/verify. The Payment module asks which merchant a secret API key
    /// (sk_test_… / sk_live_…) belongs to before serving a merchant server's request. 404 for any key
    /// that is unknown, revoked, expired, publishable or belongs to an inactive merchant.
    /// </summary>
    [HttpPost("/internal/v1/api-keys/verify")]
    public async Task<IActionResult> VerifyApiKey(
        [FromBody] VerifyApiKeyRequest request,
        [FromServices] ApiKeyVerifier verifier,
        CancellationToken cancellationToken)
    {
        var rejection = InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);
        if (rejection is not null)
        {
            return rejection;
        }

        var verified = await verifier.VerifyAsync(request.ApiKey, cancellationToken);
        return verified is null
            ? NotFound(ApiResponse<VerifiedApiKey>.Fail("api_key.invalid", "The API key is not valid."))
            : Ok(ApiResponse<VerifiedApiKey>.Ok(verified));
    }

    /// <summary>
    /// Route: POST /internal/v1/webhook-deliveries. The Payment module reports each attempt to deliver
    /// an event, so the portal's delivery history shows real events (and can resend them).
    /// </summary>
    [HttpPost("/internal/v1/webhook-deliveries")]
    public async Task<IActionResult> RecordDelivery(
        [FromBody] InternalWebhookDeliveryReport report,
        CancellationToken cancellationToken)
    {
        var rejection = InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);
        if (rejection is not null)
        {
            return rejection;
        }

        var recorded = await webhookService.RecordDeliveryAttemptAsync(report, cancellationToken);
        return recorded
            ? Ok(ApiResponse<object>.Ok(new { recorded }))
            : NotFound(ApiResponse<object>.Fail("webhook.delivery_not_recorded", "The endpoint does not belong to this merchant, or the event is not one the portal shows."));
    }
}
