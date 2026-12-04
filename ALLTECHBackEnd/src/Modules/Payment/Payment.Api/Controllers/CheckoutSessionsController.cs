using AllTech.Payments.Api.Security;
using Microsoft.AspNetCore.Authorization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;


[AllowAnonymous]
[Route(ApiRoutes.Root + "/checkout/sessions")]
public class CheckoutSessionsController : BaseApiController
{
    private readonly ICheckoutSessionService _sessionService;

    public CheckoutSessionsController(ICheckoutSessionService sessionService)
    {
        _sessionService = sessionService;
    }

    /// <summary>
    /// Creates a checkout session for a given payment intent.
    /// Returns a session token and the checkout URL.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.MerchantKey, Merchant = PaymentMerchantSource.CheckoutSessionBody)]
    [HttpPost]
    [ProducesResponseType(typeof(ApiResponse<CheckoutSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Create(
        [FromBody] CreateCheckoutSessionRequestDto request,
        CancellationToken cancellationToken)
    {
        var result = await _sessionService.CreateSessionAsync(request, cancellationToken);
        return Ok(ApiResponse<CheckoutSessionDto>.Ok(result));
    }

    /// <summary>
    /// Resolves a checkout session token back to session + intent data.
    /// Called by the hosted checkout Angular page.
    /// </summary>
    [PaymentAccess(PaymentCallers.Public)]
    [HttpGet("{token}")]
    [ProducesResponseType(typeof(ApiResponse<CheckoutSessionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Resolve(
        string token,
        CancellationToken cancellationToken)
    {
        var result = await _sessionService.ResolveSessionAsync(token, cancellationToken);

        if (result is null)
        {
            return NotFound(ApiResponse<CheckoutSessionDto>.Fail(
                "checkout.session_not_found",
                "Checkout session not found or expired."));
        }

        return Ok(ApiResponse<CheckoutSessionDto>.Ok(result));
    }

    /// <summary>
    /// Marks a checkout session as completed (e.g. after successful payment).
    /// </summary>
    [PaymentAccess(PaymentCallers.Public)]
    [HttpPost("{token}/complete")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Complete(
        string token,
        CancellationToken cancellationToken)
    {
        await _sessionService.CompleteSessionAsync(token, cancellationToken);
        return Ok(ApiResponse<string>.Ok("Session completed."));
    }
}
