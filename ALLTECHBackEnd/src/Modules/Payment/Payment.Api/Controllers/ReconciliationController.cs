using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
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
[Route(ApiRoutes.Payments + "/reconciliation")]
public class ReconciliationController : BaseApiController
{
    private readonly IReconciliationService _reconciliationService;

    public ReconciliationController(IReconciliationService reconciliationService)
    {
        _reconciliationService = reconciliationService;
    }

    /// <summary>
    /// Ingests a provider settlement statement batch.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("statements")]
    [ProducesResponseType(typeof(ApiResponse<ReconciliationStatementDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> IngestStatement(
        [FromBody] IngestStatementRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _reconciliationService.IngestStatementAsync(request, cancellationToken);
        return Ok(ApiResponse<ReconciliationStatementDto>.Ok(result));
    }

    /// <summary>
    /// Triggers automated matching for an ingested statement against internal transactions.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPost("statements/{statementId:guid}/match")]
    [ProducesResponseType(typeof(ApiResponse<ReconciliationStatementDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> RunMatching(
        Guid statementId,
        CancellationToken cancellationToken = default)
    {
        var result = await _reconciliationService.RunMatchingAsync(statementId, cancellationToken);
        return Ok(ApiResponse<ReconciliationStatementDto>.Ok(result));
    }

    /// <summary>
    /// Retrieves a single reconciliation statement by ID.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.view")]
    [HttpGet("statements/{statementId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ReconciliationStatementDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatement(
        Guid statementId,
        CancellationToken cancellationToken = default)
    {
        var result = await _reconciliationService.GetStatementAsync(statementId, cancellationToken);
        return Ok(ApiResponse<ReconciliationStatementDto>.Ok(result));
    }

    /// <summary>
    /// Lists reconciliation statements with optional filters.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.view")]
    [HttpGet("statements")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ReconciliationStatementDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetStatements(
        [FromQuery] Guid? merchantId = null,
        [FromQuery] string? providerCode = null,
        [FromQuery] string? status = null,
        [FromQuery] int limit = 50,
        CancellationToken cancellationToken = default)
    {
        var results = await _reconciliationService.GetStatementsAsync(
            merchantId, providerCode, status, limit, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ReconciliationStatementDto>>.Ok(results));
    }

    /// <summary>
    /// Retrieves discrepancy/exception items for a specific statement.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.view")]
    [HttpGet("statements/{statementId:guid}/exceptions")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<ReconciliationItemDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetExceptions(
        Guid statementId,
        [FromQuery] string? matchStatus = null,
        CancellationToken cancellationToken = default)
    {
        var exceptions = await _reconciliationService.GetExceptionsAsync(
            statementId, matchStatus, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<ReconciliationItemDto>>.Ok(exceptions));
    }

    /// <summary>
    /// Updates status or resolution notes for a financial exception line item.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "settlement.manage")]
    [HttpPatch("exceptions/{itemId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<ReconciliationItemDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateException(
        Guid itemId,
        [FromBody] UpdateExceptionRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _reconciliationService.UpdateExceptionAsync(
            itemId, request, cancellationToken);
        return Ok(ApiResponse<ReconciliationItemDto>.Ok(result));
    }
}
