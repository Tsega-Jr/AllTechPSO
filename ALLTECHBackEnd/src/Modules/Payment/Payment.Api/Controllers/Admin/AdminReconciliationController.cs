using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/reconciliation")]
public class AdminReconciliationController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet("runs")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminReconciliationRunDto>>>> Runs(
        [FromQuery] AdminPageQuery query, [FromQuery] string? status, [FromQuery] string? providerCode, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminReconciliationRunDto>>.Ok(await queries.ListReconciliationRunsAsync(query, status, providerCode, ct)));

    [HttpPost("runs")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminReconciliationRunDto>>> Start([FromBody] AdminReconciliationRunRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminReconciliationRunDto>.Ok(await commands.StartReconciliationRunAsync(body ?? new(null, null, null, null, null, "ETB", null, null, null), ActorName, ct)));

    [HttpGet("runs/{id:guid}")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminReconciliationRunDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminReconciliationRunDto>.Ok(await queries.GetReconciliationRunAsync(id, ct)));

    [HttpGet("runs/{id:guid}/items")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminReconciliationExceptionDto>>>> Items(Guid id, [FromQuery] string? matchStatus, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminReconciliationExceptionDto>>.Ok(await queries.GetReconciliationRunItemsAsync(id, matchStatus, ct)));

    [HttpGet("exceptions")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminReconciliationExceptionDto>>>> Exceptions(
        [FromQuery] AdminPageQuery query, [FromQuery] string? status, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminReconciliationExceptionDto>>.Ok(await queries.ListReconciliationExceptionsAsync(query, status, ct)));

    [HttpGet("exceptions/{id:guid}")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminReconciliationExceptionDto>>> Exception(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminReconciliationExceptionDto>.Ok(await queries.GetReconciliationExceptionAsync(id, ct)));

    [HttpPost("exceptions/{id:guid}/resolve")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminReconciliationExceptionDto>>> Resolve(Guid id, [FromBody] AdminExceptionResolutionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminReconciliationExceptionDto>.Ok(await commands.ResolveReconciliationExceptionAsync(id, body ?? new(null, null, null, null), ActorName, ct)));

    [HttpGet("summary")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialSummaryDto>>> Summary(CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialSummaryDto>.Ok(await queries.GetReconciliationSummaryAsync(ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
