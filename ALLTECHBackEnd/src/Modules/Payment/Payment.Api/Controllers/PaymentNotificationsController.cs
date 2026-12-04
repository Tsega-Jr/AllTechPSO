using AllTech.Payments.Api.Security;
using System;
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

public record ResendReceiptRequestDto(
    string? OverridePhone = null,
    string? OverrideEmail = null);

[AllowAnonymous]
[Route(ApiRoutes.Payments + "/notifications")]
public class PaymentNotificationsController : BaseApiController
{
    private readonly IPaymentNotificationService _notificationService;
    private readonly ISmsSender _smsSender;

    public PaymentNotificationsController(
        IPaymentNotificationService notificationService,
        ISmsSender smsSender)
    {
        _notificationService = notificationService;
        _smsSender = smsSender;
    }

    /// <summary>
    /// Resends digital payment receipt via SMS and/or Email for a payment intent.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.manage", Merchant = PaymentMerchantSource.IntentArgument)]
    [HttpPost("receipts/intents/{intentId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<NotificationDispatchResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> ResendReceipt(
        Guid intentId,
        [FromBody] ResendReceiptRequestDto? request = null,
        CancellationToken cancellationToken = default)
    {
        if (!AllTech.Payments.Implementation.Security.PlatformReceipts.Enabled())
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<NotificationDispatchResult>.Fail(
                "receipts.platform_disabled",
                "ALL-Tech Payment does not send receipts. The merchant sends its own receipt from the payment webhook."));
        }

        var result = await _notificationService.ResendReceiptAsync(
            intentId,
            request?.OverridePhone,
            request?.OverrideEmail,
            cancellationToken);

        return Ok(ApiResponse<NotificationDispatchResult>.Ok(result));
    }

    /// <summary>
    /// Dispatches an ad-hoc SMS notification (e.g. for merchant alerts or testing).
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("sms")]
    [ProducesResponseType(typeof(ApiResponse<SmsSendResult>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SendSms(
        [FromBody] SmsMessageRequest request,
        CancellationToken cancellationToken = default)
    {
        var result = await _smsSender.SendSmsAsync(request, cancellationToken);
        if (!result.Success)
        {
            return BadRequest(ApiResponse<SmsSendResult>.Fail(
                "sms.failed", result.Error ?? "Failed to send SMS"));
        }

        return Ok(ApiResponse<SmsSendResult>.Ok(result));
    }
}
