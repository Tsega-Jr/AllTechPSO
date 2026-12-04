using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Approvals.Services;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using P = AllTech.Admin.Api.Security.AdminPermissions;

namespace AllTech.Admin.Api.Controllers;

/// <summary>
/// Approval queue, decisions, execution history and failed operations. Who may decide a
/// specific request is enforced by its ApprovalPolicy inside the service.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/admin/approvals")]
public class ApprovalsController(
    IApprovalService approvals,
    IApprovalOperationsService operations,
    IApprovalPolicyService policies) : BaseApiController
{
    // Payment staff reach these through the finance screens; their policies still decide
    // which requests they may create or approve.
    [HttpGet]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsRefund, P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<PagedApprovals>>> List(
        [FromQuery] string? status,
        [FromQuery] string? actionType,
        [FromQuery] string? actionTypePrefix,
        [FromQuery] string? module,
        [FromQuery] string? riskLevel,
        [FromQuery] string? priority,
        [FromQuery] string? executionState,
        [FromQuery] string? search,
        [FromQuery] string? targetEntityIds,
        [FromQuery] bool mine = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var filter = new ApprovalFilter(status, actionType, null, mine, page, Math.Clamp(pageSize, 1, 100),
            module, riskLevel, priority, actionTypePrefix, executionState, search, ParseIds(targetEntityIds));
        var result = await approvals.ListAsync(filter, CurrentActor!.UserId, ct);
        return Ok(ApiResponse<PagedApprovals>.Ok(result));
    }

    [HttpGet("summary")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsRefund, P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalSummaryDto>>> Summary(CancellationToken ct)
        => Ok(ApiResponse<ApprovalSummaryDto>.Ok(await approvals.SummaryAsync(CurrentActor!.UserId, await HttpContext.CallerAsync(ct), ct)));

    [HttpGet("workflows")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<WorkflowDto>>>> Workflows(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<WorkflowDto>>.Ok(await policies.ListWorkflowsAsync(ct)));

    [HttpGet("executions")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove)]
    public async Task<ActionResult<ApiResponse<PagedExecutions>>> Executions(
        [FromQuery] string? executionState,
        [FromQuery] string? module,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var result = await operations.ListExecutionsAsync(executionState, module, page, Math.Clamp(pageSize, 1, 100), ct);
        return Ok(ApiResponse<PagedExecutions>.Ok(result));
    }

    [HttpGet("failed-operations")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FailedOperationDto>>>> FailedOperations(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FailedOperationDto>>.Ok(await operations.ListFailedAsync(ct)));

    [HttpGet("failed-operations/{id:guid}/payload")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove)]
    public async Task<ActionResult<ApiResponse<FailedOperationPayloadDto>>> FailedOperationPayload(Guid id, CancellationToken ct)
        => Ok(ApiResponse<FailedOperationPayloadDto>.Ok(await operations.GetPayloadAsync(id, ct)));

    [HttpPost("failed-operations/{id:guid}/retry")]
    [RequiresPermission(P.ApprovalDecide, P.ConfigApprove, P.MerchantsApprove, P.ApprovalRead)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> RetryFailedOperation(Guid id, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(await operations.RetryAsync(id, CurrentActor!, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsRefund, P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await approvals.GetAsync(id, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigEdit, P.MerchantsView,
        P.PaymentsRefund, P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Create(
        [FromBody] CreateApprovalRequest request,
        CancellationToken ct)
    {
        var result = await approvals.CreateAsync(request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost("{id:guid}/approve")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Approve(
        Guid id,
        [FromBody] DecideApprovalRequest request,
        CancellationToken ct)
    {
        var authorization = Request.Headers.Authorization.ToString();
        var correlationId = Request.Headers["X-Correlation-Id"].ToString();
        var result = await approvals.ApproveAsync(
            id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, authorization, correlationId, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost("{id:guid}/reject")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Reject(
        Guid id,
        [FromBody] DecideApprovalRequest request,
        CancellationToken ct)
    {
        var result = await approvals.RejectAsync(id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost("{id:guid}/request-changes")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> RequestChanges(
        Guid id,
        [FromBody] DecideApprovalRequest request,
        CancellationToken ct)
    {
        var result = await approvals.RequestChangesAsync(id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost("{id:guid}/cancel")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigEdit, P.MerchantsView,
        P.PaymentsRefund, P.PaymentsManage, P.SettlementManage)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Cancel(Guid id, CancellationToken ct)
    {
        var result = await approvals.CancelAsync(id, CurrentActor!, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    [HttpPost("{id:guid}/retry-execution")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigApprove, P.MerchantsApprove)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> RetryExecution(Guid id, CancellationToken ct)
    {
        var result = await approvals.RetryExecutionAsync(id, CurrentActor!, ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    /// <summary>Comma-separated GUIDs; malformed values are ignored, capped at 100.</summary>
    private static IReadOnlyList<Guid>? ParseIds(string? csv)
    {
        if (string.IsNullOrWhiteSpace(csv)) return null;
        var ids = csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : Guid.Empty)
            .Where(g => g != Guid.Empty)
            .Distinct()
            .Take(100)
            .ToList();
        return ids.Count == 0 ? null : ids;
    }
}

[ApiController]
[Authorize]
[Route("api/v1/admin/approval-policies")]
public class ApprovalPoliciesController(IApprovalPolicyService policies) : BaseApiController
{
    // Read-only; payment staff read it to see who approves their actions.
    [HttpGet]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsView, P.SettlementView)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ApprovalPolicyDto>>>> List(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ApprovalPolicyDto>>.Ok(await policies.ListAsync(ct)));

    [HttpGet("{actionType}")]
    [RequiresPermission(P.ApprovalRead, P.ApprovalDecide, P.ConfigView, P.ConfigApprove, P.MerchantsApprove,
        P.PaymentsView, P.SettlementView)]
    public async Task<ActionResult<ApiResponse<ApprovalPolicyDto>>> Get(string actionType, CancellationToken ct)
        => Ok(ApiResponse<ApprovalPolicyDto>.Ok(await policies.GetAsync(actionType, ct)));

    /// <summary>Proposes a policy edit. It only takes effect once another staff member approves it.</summary>
    [HttpPost("{actionType}/change-requests")]
    [RequiresPermission(P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> ProposeChange(
        string actionType,
        [FromBody] ProposePolicyChangeRequest request,
        CancellationToken ct)
    {
        var result = await policies.ProposeChangeAsync(actionType, request, CurrentActor!, await HttpContext.CallerAsync(ct),
            RemoteIpAddress, Request.Headers.Authorization.ToString(), ct);
        return Ok(ApiResponse<ApprovalDto>.Ok(result));
    }

    /// <summary>
    /// Live preview for the policy editor: whether enough active staff could approve under the
    /// proposed values. The same check runs again when the change is submitted.
    /// </summary>
    [HttpGet("{actionType}/approver-capacity")]
    [RequiresPermission(P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApproverCapacityDto>>> ApproverCapacity(
        string actionType,
        [FromQuery] string? proposer,
        [FromQuery] string? approver,
        [FromQuery] int required = 1,
        [FromQuery] bool forbiddenSameRole = false,
        [FromQuery] long? threshold = null,
        CancellationToken ct = default)
    {
        var result = await policies.CheckCapacityAsync(actionType, proposer ?? "", approver ?? "", Math.Clamp(required, 0, 5),
            forbiddenSameRole, threshold, Request.Headers.Authorization.ToString(), ct);
        return Ok(ApiResponse<ApproverCapacityDto>.Ok(result));
    }
}
