using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/refunds")]
public class AdminRefundsController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminRefundDto>>>> List([FromQuery] AdminRefundFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminRefundDto>>.Ok(await queries.ListRefundsAsync(filter, ct)));

    [HttpGet("summary")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialSummaryDto>>> Summary(CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialSummaryDto>.Ok(await queries.GetRefundSummaryAsync(ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminRefundDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminRefundDto>.Ok(await queries.GetRefundAsync(id, ct)));

    [HttpPost("{id:guid}/approve")]
    [RequiresPermission("payments.refund")]
    public async Task<ActionResult<ApiResponse<AdminRefundDto>>> Approve(Guid id, [FromBody] AdminRefundDecisionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminRefundDto>.Ok(await commands.ApproveRefundAsync(id, body ?? new AdminRefundDecisionRequest(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/reject")]
    [RequiresPermission("payments.refund")]
    public async Task<ActionResult<ApiResponse<AdminRefundDto>>> Reject(Guid id, [FromBody] AdminRefundDecisionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminRefundDto>.Ok(await commands.RejectRefundAsync(id, body ?? new AdminRefundDecisionRequest(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/hold")]
    [RequiresPermission("payments.refund")]
    public async Task<ActionResult<ApiResponse<AdminRefundDto>>> Hold(Guid id, [FromBody] AdminRefundDecisionRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminRefundDto>.Ok(await commands.HoldRefundAsync(id, body ?? new AdminRefundDecisionRequest(null, null, null), ActorName, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
