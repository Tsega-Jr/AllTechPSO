using AllTech.Payments.Api.Security;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route(ApiRoutes.Webhooks + "/providers")]
public class PaymentWebhooksController : BaseApiController
{
    private readonly IPaymentIntentService _paymentIntentService;

    public PaymentWebhooksController(IPaymentIntentService paymentIntentService)
    {
        _paymentIntentService = paymentIntentService;
    }

    [PaymentAccess(PaymentCallers.Public)]
    [HttpPost("{provider}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Ingest(
        string provider,
        CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(Request.Body);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);

        var handled = await _paymentIntentService.HandleWebhookNotificationAsync(
            provider, rawBody, Request.Headers, cancellationToken);

        if (!handled)
        {
            return BadRequest(ApiResponse<string>.Fail(
                "webhook.unprocessed", "Webhook notification could not be processed."));
        }

        return Ok(ApiResponse<string>.Ok("Webhook received and processed."));
    }
}
