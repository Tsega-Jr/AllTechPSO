using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin")]
public class AdminRiskAndExceptionsController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet("risk/rules")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<RiskRuleDto>>>> Rules(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<RiskRuleDto>>.Ok(await queries.ListRiskRulesAsync(ct)));

    [HttpGet("risk/alerts")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminRiskAlertDto>>>> Alerts([FromQuery] AdminPageQuery query, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminRiskAlertDto>>.Ok(await queries.ListRiskAlertsAsync(query, ct)));

    [HttpGet("risk/alerts/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminRiskAlertDto>>> Alert(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminRiskAlertDto>.Ok(await queries.GetRiskAlertAsync(id, ct)));

    [HttpGet("risk/investigations")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminDisputeDto>>>> Investigations([FromQuery] AdminPageQuery query, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminDisputeDto>>.Ok(await queries.ListRiskInvestigationsAsync(query, ct)));

    [HttpGet("risk/summary")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialSummaryDto>>> RiskSummary(CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialSummaryDto>.Ok(await queries.GetRiskSummaryAsync(ct)));

    [HttpGet("financial-exceptions")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminFinancialExceptionDto>>>> Exceptions(
        [FromQuery] AdminPageQuery query, [FromQuery] string? status, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminFinancialExceptionDto>>.Ok(await queries.ListFinancialExceptionsAsync(query, status, ct)));

    [HttpGet("financial-exceptions/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialExceptionDto>>> Exception(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialExceptionDto>.Ok(await queries.GetFinancialExceptionAsync(id, ct)));

    [HttpPost("financial-exceptions/{id:guid}/assign")]
    [RequiresPermission("payments.manage")]
    public async Task<ActionResult<ApiResponse<AdminFinancialExceptionDto>>> Assign(Guid id, [FromBody] AdminExceptionAssignmentRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialExceptionDto>.Ok(await commands.AssignFinancialExceptionAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("financial-exceptions/{id:guid}/resolve")]
    [RequiresPermission("payments.manage")]
    public async Task<ActionResult<ApiResponse<AdminFinancialExceptionDto>>> Resolve(Guid id, [FromBody] AdminExceptionResolutionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialExceptionDto>.Ok(await commands.ResolveFinancialExceptionAsync(id, body ?? new(null, null, null, null), ActorName, ct)));

    [HttpPost("financial-exceptions/{id:guid}/escalate")]
    [RequiresPermission("payments.manage")]
    public async Task<ActionResult<ApiResponse<AdminFinancialExceptionDto>>> Escalate(Guid id, [FromBody] AdminExceptionResolutionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialExceptionDto>.Ok(await commands.EscalateFinancialExceptionAsync(id, body ?? new(null, null, null, null), ActorName, ct)));

    [HttpGet("fees_invoices")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminFeeInvoiceDto>>>> Fees(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminFeeInvoiceDto>>.Ok(await queries.ListFeeInvoicesAsync(ct)));

    [HttpGet("disputes")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminDisputeDto>>>> Disputes([FromQuery] AdminPageQuery query, [FromQuery] string? status, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminDisputeDto>>.Ok(await queries.ListDisputesAsync(query, status, ct)));

    [HttpGet("disputes/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminDisputeDto>>> Dispute(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminDisputeDto>.Ok(await queries.GetDisputeAsync(id, ct)));

    [HttpGet("disputes/{id:guid}/timeline")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTimelineEventDto>>>> DisputeTimeline(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTimelineEventDto>>.Ok(await queries.GetDisputeTimelineAsync(id, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
