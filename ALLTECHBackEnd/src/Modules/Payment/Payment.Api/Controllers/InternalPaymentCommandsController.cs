using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Security;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers;

[AllowAnonymous]
[Route("internal/v1")]
public class InternalPaymentCommandsController(
    IAdminPaymentCommandService commands,
    IOwnerMetricsService metrics,
    IConfiguration configuration,
    IHostEnvironment environment) : BaseApiController
{
    [HttpPost("providers/{id:guid}/configuration")]
    public async Task<IActionResult> ProviderConfiguration(Guid id, [FromBody] AdminProviderConfigurationRequest body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.SetProviderConfigurationAsync(id, body, Caller(), ct);
        return Ok(ApiResponse<AdminProviderIntegrationDto>.Ok(result));
    }

    [HttpPost("providers/{id:guid}/availability")]
    public async Task<IActionResult> ProviderAvailability(Guid id, [FromBody] AdminProviderAvailabilityRequest body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.SetProviderAvailabilityAsync(id, body, Caller(), ct);
        return Ok(ApiResponse<AdminProviderIntegrationDto>.Ok(result));
    }

    [HttpPost("routing-rules/{id:guid}/publish")]
    public async Task<IActionResult> PublishRouting(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.PublishRoutingRuleAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminRoutingRuleDto>.Ok(result));
    }

    [HttpPost("refunds/{id:guid}/approve")]
    public async Task<IActionResult> ApproveRefund(Guid id, [FromBody] AdminRefundDecisionRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.ApproveRefundAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminRefundDto>.Ok(result));
    }

    [HttpPost("settlements/{id:guid}/approve")]
    public async Task<IActionResult> ApproveSettlement(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.ApproveSettlementAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminSettlementDto>.Ok(result));
    }

    [HttpPost("settlements/{id:guid}/recalculate")]
    public async Task<IActionResult> RecalculateSettlement(Guid id, [FromBody] AdminSettlementRecalculationRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.RecalculateSettlementAsync(id, body ?? new(null, null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminSettlementDto>.Ok(result));
    }

    [HttpPost("payouts/{id:guid}/hold")]
    public async Task<IActionResult> HoldPayout(Guid id, [FromBody] AdminPayoutHoldRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.HoldPayoutAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminPayoutDto>.Ok(result));
    }

    [HttpPost("payouts/{id:guid}/release")]
    public async Task<IActionResult> ReleasePayout(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.ReleasePayoutAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminPayoutDto>.Ok(result));
    }

    [HttpPost("payouts/{id:guid}/status-inquiry")]
    public async Task<IActionResult> InquirePayout(Guid id, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.InquirePayoutStatusAsync(id, ct);
        return Ok(ApiResponse<AdminPayoutDto>.Ok(result));
    }

    [HttpPost("payouts/{id:guid}/retry")]
    public async Task<IActionResult> RetryPayout(Guid id, [FromBody] AdminPayoutRetryRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.RetryPayoutAsync(id, body ?? new(null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminPayoutDto>.Ok(result));
    }

    [HttpPost("reconciliation/runs")]
    public async Task<IActionResult> ReconciliationRun([FromBody] AdminReconciliationRunRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.StartReconciliationRunAsync(body ?? new(null, null, null, null, null, "ETB", null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminReconciliationRunDto>.Ok(result));
    }

    [HttpPost("financial-exceptions/{id:guid}/resolve")]
    public async Task<IActionResult> ResolveException(Guid id, [FromBody] AdminExceptionResolutionRequest? body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.ResolveFinancialExceptionAsync(id, body ?? new(null, null, null, null), Caller(), ct);
        return Ok(ApiResponse<AdminFinancialExceptionDto>.Ok(result));
    }

    [HttpPost("risk/decisions")]
    public async Task<IActionResult> RiskDecision([FromBody] AdminRiskDecisionRequest body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.RecordRiskDecisionAsync(body, Caller(), ct);
        return Ok(ApiResponse<AdminCommandResultDto>.Ok(result));
    }

    [HttpPost("ledger/adjustments")]
    public async Task<IActionResult> LedgerAdjustment([FromBody] AdminLedgerAdjustmentRequest body, CancellationToken ct)
    {
        if (Reject() is { } rejected) return rejected;
        var result = await commands.PostLedgerAdjustmentAsync(body, Caller(), ct);
        return Ok(ApiResponse<AdminLedgerEntryDto>.Ok(result));
    }

    [HttpGet("metrics/refunds")]
    public async Task<IActionResult> RefundMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetRefundMetricsAsync(ct)));

    [HttpGet("metrics/payouts")]
    public async Task<IActionResult> PayoutMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetPayoutMetricsAsync(ct)));

    [HttpGet("metrics/settlements")]
    public async Task<IActionResult> SettlementMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetSettlementMetricsAsync(ct)));

    [HttpGet("metrics/reconciliation")]
    public async Task<IActionResult> ReconciliationMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetReconciliationMetricsAsync(ct)));

    [HttpGet("metrics/ledger")]
    public async Task<IActionResult> LedgerMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetLedgerMetricsAsync(ct)));

    [HttpGet("metrics/exceptions")]
    public async Task<IActionResult> ExceptionMetrics(CancellationToken ct)
        => Ok(ApiResponse<AdminMetricCountDto>.Ok(await metrics.GetExceptionMetricsAsync(ct)));

    [HttpGet("health")]
    public IActionResult Health()
        => Ok(ApiResponse<object>.Ok(new { status = "ok", service = "Payment", timestampUtc = DateTime.UtcNow }));

    private IActionResult? Reject() => InternalApiKey.RejectIfUnauthorized(Request, configuration, environment);

    private string Caller()
    {
        if (Request.Headers.TryGetValue("X-Actor", out var actor) && !string.IsNullOrWhiteSpace(actor))
            return actor.ToString();
        return "admin-service";
    }
}
