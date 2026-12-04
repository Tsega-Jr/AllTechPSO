using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.DTOs;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Merchants.Api.Controllers;

/// <summary>
/// Merchant BFF for payment links. Authentication, merchant resolution and
/// permission checks happen here; the Payment service owns the data and the
/// public link checkout flow.
/// </summary>
[Authorize]
[Route("api/v1/merchants/me/payment-links")]
public class PaymentLinksController(
    IMerchantService merchantService,
    IPaymentApiClient paymentApiClient) : BaseApiController
{
    /// <summary>
    /// Lists the authenticated merchant's payment links (newest first).
    /// </summary>
    [HttpGet]
    [RequiresPermission("merchant.paymentlinks.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<PaymentLinkDto>>>> List(CancellationToken cancellationToken = default)
    {
        var merchant = await ResolveMerchantAsync(cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<IReadOnlyList<PaymentLinkDto>>.Fail("merchant.not_found", "Merchant not found."));
        }

        var links = await paymentApiClient.GetPaymentLinksAsync(merchant.Id, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<PaymentLinkDto>>.Ok(links));
    }

    /// <summary>
    /// Retrieves a single payment link (including invite delivery states and usage).
    /// </summary>
    [HttpGet("{id:guid}")]
    [RequiresPermission("merchant.paymentlinks.view")]
    public async Task<ActionResult<ApiResponse<PaymentLinkDto>>> Get(Guid id, CancellationToken cancellationToken = default)
    {
        var merchant = await ResolveMerchantAsync(cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentLinkDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var link = await paymentApiClient.GetPaymentLinkAsync(merchant.Id, id, cancellationToken);
        if (link is null)
        {
            return NotFound(ApiResponse<PaymentLinkDto>.Fail("paymentlink.not_found", "Payment link not found."));
        }

        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    /// <summary>
    /// Creates a payment link: basic (amount + currency) or detailed
    /// (item type, price breakdown, expiry, usage cap, customer invites).
    /// </summary>
    [HttpPost]
    [RequiresPermission("merchant.paymentlinks.manage")]
    public async Task<ActionResult<ApiResponse<PaymentLinkDto>>> Create(
        [FromBody] CreatePaymentLinkRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var merchant = await ResolveMerchantAsync(cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentLinkDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var link = await paymentApiClient.CreatePaymentLinkAsync(merchant.Id, request, cancellationToken);
        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    /// <summary>
    /// Enables or disables a payment link (active | disabled).
    /// </summary>
    [HttpPost("{id:guid}/status")]
    [RequiresPermission("merchant.paymentlinks.manage")]
    public async Task<ActionResult<ApiResponse<PaymentLinkDto>>> UpdateStatus(
        Guid id,
        [FromBody] PaymentLinkStatusRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var merchant = await ResolveMerchantAsync(cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentLinkDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var link = await paymentApiClient.UpdatePaymentLinkStatusAsync(merchant.Id, id, request.Status, cancellationToken);
        return Ok(ApiResponse<PaymentLinkDto>.Ok(link));
    }

    /// <summary>
    /// Opens the hosted checkout for a link slug (mints a PaymentIntent for the
    /// stored amount) - used by the portal's "Open" action to test a link.
    /// </summary>
    [HttpPost("{slug}/checkout")]
    [RequiresPermission("merchant.paymentlinks.view")]
    public async Task<ActionResult<ApiResponse<PaymentLinkCheckoutDto>>> OpenCheckout(
        string slug,
        CancellationToken cancellationToken = default)
    {
        var merchant = await ResolveMerchantAsync(cancellationToken);
        if (merchant is null)
        {
            return NotFound(ApiResponse<PaymentLinkCheckoutDto>.Fail("merchant.not_found", "Merchant not found."));
        }

        var checkout = await paymentApiClient.OpenPaymentLinkCheckoutAsync(slug, cancellationToken);
        return Ok(ApiResponse<PaymentLinkCheckoutDto>.Ok(checkout));
    }

    private async Task<MerchantDto?> ResolveMerchantAsync(CancellationToken cancellationToken)
    {
        var userId = CurrentActor?.UserId ?? Guid.Empty;
        return await merchantService.GetCurrentAsync(userId, cancellationToken);
    }
}
