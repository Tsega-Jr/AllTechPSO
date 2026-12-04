using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/payouts")]
public class AdminPayoutsController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminPayoutDto>>>> List([FromQuery] AdminPayoutFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminPayoutDto>>.Ok(await queries.ListPayoutsAsync(filter, ct)));

    [HttpGet("summary")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminFinancialSummaryDto>>> Summary(CancellationToken ct)
        => Ok(ApiResponse<AdminFinancialSummaryDto>.Ok(await queries.GetPayoutSummaryAsync(ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await queries.GetPayoutAsync(id, ct)));

    [HttpGet("{id:guid}/attempts")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminPayoutAttemptDto>>>> Attempts(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminPayoutAttemptDto>>.Ok(await queries.GetPayoutAttemptsAsync(id, ct)));

    [HttpGet("{id:guid}/timeline")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTimelineEventDto>>>> Timeline(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTimelineEventDto>>.Ok(await queries.GetPayoutTimelineAsync(id, ct)));

    [HttpPost("{id:guid}/hold")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Hold(Guid id, [FromBody] AdminPayoutHoldRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await commands.HoldPayoutAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/release")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Release(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await commands.ReleasePayoutAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/approve")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Approve(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await commands.ApprovePayoutAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/reject")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Reject(Guid id, [FromBody] AdminReasonRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await commands.RejectPayoutAsync(id, body ?? new(null, null, null), ActorName, ct)));

    [HttpPost("{id:guid}/retry")]
    [RequiresPermission("settlement.manage")]
    public async Task<ActionResult<ApiResponse<AdminPayoutDto>>> Retry(Guid id, [FromBody] AdminPayoutRetryRequest? body, CancellationToken ct)
        => Ok(ApiResponse<AdminPayoutDto>.Ok(await commands.RetryPayoutAsync(id, body ?? new(null, null, null), ActorName, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
