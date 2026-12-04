using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route(ApiRoutes.Payments + "/ledger")]
public class LedgerController : BaseApiController
{
    private readonly ILedgerService _ledgerService;

    public LedgerController(ILedgerService ledgerService)
    {
        _ledgerService = ledgerService;
    }

    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/balance")]
    [ProducesResponseType(typeof(ApiResponse<MerchantLedgerBalanceDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMerchantBalance(
        Guid merchantId,
        [FromQuery] string currency = "ETB",
        CancellationToken cancellationToken = default)
    {
        var balance = await _ledgerService.GetMerchantBalanceAsync(
            merchantId, currency, cancellationToken);

        return Ok(ApiResponse<MerchantLedgerBalanceDto>.Ok(balance));
    }

    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff | PaymentCallers.MerchantKey, StaffPermission = "payments.view", Merchant = PaymentMerchantSource.MerchantIdArgument)]
    [HttpGet("merchants/{merchantId:guid}/entries")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<LedgerEntrySummaryDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMerchantEntries(
        Guid merchantId,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var entries = await _ledgerService.GetMerchantEntriesAsync(
            merchantId, limit, cancellationToken);

        return Ok(ApiResponse<IReadOnlyList<LedgerEntrySummaryDto>>.Ok(entries));
    }

    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("intents/{intentId:guid}/settle")]
    [ProducesResponseType(typeof(ApiResponse<Transaction>), StatusCodes.Status200OK)]
    public async Task<IActionResult> SettlePayment(
        Guid intentId,
        CancellationToken cancellationToken = default)
    {
        var transaction = await _ledgerService.SettlePaymentToLedgerAsync(
            intentId, null, cancellationToken);

        return Ok(ApiResponse<Transaction>.Ok(transaction));
    }
}
