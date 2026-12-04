using AllTech.Payments.Api.Security;
using System;
using System.Collections.Generic;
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

[AllowAnonymous]
[Route(ApiRoutes.Payments + "/risk")]
public class RiskController : BaseApiController
{
    private readonly IRiskService _riskService;
    private readonly IRiskCaseService _riskCaseService;

    public RiskController(IRiskService riskService, IRiskCaseService riskCaseService)
    {
        _riskService = riskService;
        _riskCaseService = riskCaseService;
    }

    /// <summary>
    /// Evaluates payment fraud and velocity risk.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("evaluate")]
    [ProducesResponseType(typeof(ApiResponse<RiskEvaluationResultDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> EvaluateRisk(
        [FromBody] RiskEvaluationRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var result = await _riskService.EvaluatePaymentRiskAsync(request, cancellationToken);
        return Ok(ApiResponse<RiskEvaluationResultDto>.Ok(result));
    }

    /// <summary>
    /// Lists active risk rules for a merchant or platform-wide.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.view")]
    [HttpGet("rules")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<RiskRuleDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetRules(
        [FromQuery] Guid? merchantId = null,
        CancellationToken cancellationToken = default)
    {
        var rules = await _riskService.GetRiskRulesAsync(merchantId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<RiskRuleDto>>.Ok(rules));
    }

    /// <summary>
    /// Creates a new risk rule.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("rules")]
    [ProducesResponseType(typeof(ApiResponse<RiskRuleDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> CreateRule(
        [FromBody] CreateRiskRuleRequestDto request,
        CancellationToken cancellationToken = default)
    {
        var rule = await _riskService.CreateRiskRuleAsync(request, cancellationToken);
        return Ok(ApiResponse<RiskRuleDto>.Ok(rule));
    }

    /// <summary>
    /// Retrieves recent velocity counters for a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.view")]
    [HttpGet("merchants/{merchantId:guid}/velocity")]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<VelocityCounterDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetVelocity(
        Guid merchantId,
        CancellationToken cancellationToken = default)
    {
        var counters = await _riskService.GetVelocityCountersAsync(merchantId, cancellationToken);
        return Ok(ApiResponse<IReadOnlyList<VelocityCounterDto>>.Ok(counters));
    }

    /// <summary>
    /// [API 8] Returns paginated risk/dispute/chargeback cases for a merchant.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.view")]
    [HttpGet("cases/merchants/{merchantId:guid}")]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<RiskCaseDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetCases(
        Guid merchantId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await _riskCaseService.GetMerchantCasesAsync(merchantId, page, pageSize, cancellationToken);
        return Ok(ApiResponse<PagedResult<RiskCaseDto>>.Ok(result));
    }

    /// <summary>
    /// [API 9] Submits file evidence for a risk or dispute case.
    /// Accepted formats: PDF, PNG, JPG, GIF, TXT, DOC, DOCX. Max size: 10 MB.
    /// Case status automatically advances from 'open' to 'under_review'.
    /// </summary>
    [PaymentAccess(PaymentCallers.Service | PaymentCallers.Staff, StaffPermission = "payments.manage")]
    [HttpPost("cases/{caseId:guid}/evidence")]
    [ProducesResponseType(typeof(ApiResponse<RiskEvidenceDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SubmitEvidence(
        Guid caseId,
        [FromQuery] Guid merchantId,
        IFormFile file,
        CancellationToken cancellationToken = default)
    {
        var evidence = await _riskCaseService.SubmitEvidenceAsync(caseId, merchantId, file, cancellationToken);
        return Ok(ApiResponse<RiskEvidenceDto>.Ok(evidence));
    }
}

