using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/settlements")]
public class AdminSettlementsController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminSettlementDto>>>> List([FromQuery] AdminSettlementFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminSettlementDto>>.Ok(await queries.ListSettlementsAsync(filter, ct)));

    [HttpGet("summary")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialSummaryDto>>> Summary(CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialSummaryDto>.Ok(await queries.GetSettlementSummaryAsync(ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminSettlementDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminSettlementDto>.Ok(await queries.GetSettlementAsync(id, ct)));

    [HttpGet("{id:guid}/items")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminSettlementItemDto>>>> Items(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminSettlementItemDto>>.Ok(await queries.GetSettlementItemsAsync(id, ct)));

    [HttpGet("{id:guid}/timeline")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTimelineEventDto>>>> Timeline(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTimelineEventDto>>.Ok(await queries.GetSettlementTimelineAsync(id, ct)));

    [HttpPost("{id:guid}/recalculate")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminSettlementDto>>> Recalculate(Guid id, [FromBody] AdminSettlementRecalculationRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminSettlementDto>.Ok(await commands.RecalculateSettlementAsync(id, body ?? new(null, null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/hold")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminSettlementDto>>> Hold(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminSettlementDto>.Ok(await commands.HoldSettlementAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/approve")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminSettlementDto>>> Approve(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminSettlementDto>.Ok(await commands.ApproveSettlementAsync(id, body ?? new(null, null, null), ActorName, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
