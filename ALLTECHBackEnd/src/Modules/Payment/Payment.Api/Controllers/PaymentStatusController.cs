using AllTech.Payments.Api.Security;
using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

/// <summary>
/// [API 6] Live payment status inquiry.
///
/// Provider Safety:
///   Only Telebirr performs an actual provider query.
///   All other providers (CBE Birr, M-Pesa, Awash, Cybersource) return
///   an explicit "not supported" response — IsPaid is never fabricated.
///
/// Ownership:
///   The merchantId query parameter is used to verify that the caller
///   owns the referenced payment intent. Requests for intents belonging
///   to other merchants return 403 Forbidden.
/// </summary>
[AllowAnonymous]
[Route(ApiRoutes.Payments + "/status")]
public class PaymentStatusController : BaseApiController
{
    private readonly IPaymentStatusService _paymentStatusService;

    public PaymentStatusController(IPaymentStatusService paymentStatusService)
    {
        _paymentStatusService = paymentStatusService;
    }

    /// <summary>
    /// Queries the live payment status from the originating provider.
    /// </summary>
    /// <param name="refOrId">PaymentIntent GUID or merchant order reference string.</param>
    /// <param name="merchantId">Merchant identifier for ownership verification.</param>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("{refOrId}")]
    [ProducesResponseType(typeof(ApiResponse<PaymentStatusInquiryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentStatus(
        string refOrId,
        [FromQuery] Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var result = await _paymentStatusService.InquireStatusAsync(refOrId, merchantId, cancellationToken);
        return Ok(ApiResponse<PaymentStatusInquiryDto>.Ok(result));
    }
}
