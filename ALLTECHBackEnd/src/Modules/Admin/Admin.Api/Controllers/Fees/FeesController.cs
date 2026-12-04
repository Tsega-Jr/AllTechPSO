using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.Fees.DTOs;
using AllTech.Admin.Implementation.Fees.Services;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using P = AllTech.Admin.Api.Security.AdminPermissions;

namespace AllTech.Admin.Api.Controllers.Fees;

/// <summary>
/// Fee plans, versions and rules. Admin's DB is the system of record for fee configuration;
/// activation goes through the approval engine and is not synced to Payment yet.
/// </summary>
[ApiController]
[Authorize]
[Route("api/v1/admin/fees")]
public class FeePlansController(IFeePlanService fees, IFeeDashboardService dashboard) : BaseApiController
{
    // ── Dashboard & audit ────────────────────────────────────────────────────

    [HttpGet("dashboard")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<FeeDashboardDto>>> Dashboard(CancellationToken ct)
        => Ok(ApiResponse<FeeDashboardDto>.Ok(await dashboard.GetAsync(ct)));

    /// <summary>Fee changes from Admin's audit log. entityIds is a comma-separated list.</summary>
    [HttpGet("audit")]
    [RequiresPermission(P.FeePlansView, P.ConfigView, "audit.view")]
    public async Task<ActionResult<ApiResponse<PagedAuditLogs>>> Audit(
        [FromQuery] string? search, [FromQuery] string? entityType, [FromQuery] string? entityIds,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default)
    {
        var ids = string.IsNullOrWhiteSpace(entityIds)
            ? null
            : entityIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var filter = new FeeAuditFilter(search, entityType, ids, from, to, page, pageSize);
        return Ok(ApiResponse<PagedAuditLogs>.Ok(await dashboard.AuditAsync(filter, ct)));
    }

    // ── Plans ────────────────────────────────────────────────────────────────

    [HttpGet("plans")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FeePlanListItemDto>>>> ListPlans(
        [FromQuery] string? status, [FromQuery] string? search, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FeePlanListItemDto>>.Ok(await fees.ListPlansAsync(status, search, ct)));

    [HttpGet("plans/{id:guid}")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<FeePlanDto>>> GetPlan(Guid id, CancellationToken ct)
        => Ok(ApiResponse<FeePlanDto>.Ok(await fees.GetPlanAsync(id, ct)));

    [HttpPost("plans")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanDto>>> CreatePlan([FromBody] CreateFeePlanRequest request, CancellationToken ct)
    {
        var result = await fees.CreatePlanAsync(request, CurrentActor!, ct);
        return CreatedAtAction(nameof(GetPlan), new { id = result.Id }, ApiResponse<FeePlanDto>.Ok(result));
    }

    [HttpPut("plans/{id:guid}")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanDto>>> UpdatePlan(Guid id, [FromBody] UpdateFeePlanRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeePlanDto>.Ok(await fees.UpdatePlanAsync(id, request, CurrentActor!, ct)));

    [HttpPost("plans/{id:guid}/suspend")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> SuspendPlan(Guid id, [FromBody] FeeReasonRequest request, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(
            await fees.SuspendPlanAsync(id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct)));

    [HttpPost("plans/{id:guid}/reinstate")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> ReinstatePlan(Guid id, [FromBody] FeeReasonRequest request, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(
            await fees.ReinstatePlanAsync(id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct)));

    [HttpPost("plans/{id:guid}/archive")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanDto>>> ArchivePlan(Guid id, [FromBody] FeeReasonRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeePlanDto>.Ok(await fees.ArchivePlanAsync(id, request, CurrentActor!, ct)));

    // ── Versions ─────────────────────────────────────────────────────────────

    [HttpGet("plans/{id:guid}/versions")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FeePlanVersionSummaryDto>>>> ListVersions(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<FeePlanVersionSummaryDto>>.Ok(await fees.ListVersionsAsync(id, ct)));

    [HttpPost("plans/{id:guid}/versions")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanVersionDto>>> CreateVersion(
        Guid id, [FromBody] CreateFeePlanVersionRequest request, CancellationToken ct)
    {
        var result = await fees.CreateVersionAsync(id, request, CurrentActor!, ct);
        return CreatedAtAction(nameof(GetVersion), new { versionId = result.Id }, ApiResponse<FeePlanVersionDto>.Ok(result));
    }

    [HttpGet("plans/{id:guid}/compare")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<FeeVersionComparisonDto>>> Compare(
        Guid id, [FromQuery] Guid from, [FromQuery] Guid to, CancellationToken ct)
        => Ok(ApiResponse<FeeVersionComparisonDto>.Ok(await fees.CompareAsync(id, from, to, ct)));

    [HttpGet("versions")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<PagedFeeVersions>>> VersionHistory(
        [FromQuery] Guid? planId, [FromQuery] string? status, [FromQuery] Guid? createdBy, [FromQuery] Guid? approvedBy,
        [FromQuery] DateTime? from, [FromQuery] DateTime? to, [FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        var filter = new FeeVersionHistoryFilter(planId, status, createdBy, approvedBy, from, to, page, pageSize);
        return Ok(ApiResponse<PagedFeeVersions>.Ok(await fees.VersionHistoryAsync(filter, ct)));
    }

    [HttpGet("versions/{versionId:guid}")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<FeePlanVersionDto>>> GetVersion(Guid versionId, CancellationToken ct)
        => Ok(ApiResponse<FeePlanVersionDto>.Ok(await fees.GetVersionAsync(versionId, ct)));

    [HttpPut("versions/{versionId:guid}")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanVersionDto>>> UpdateVersion(
        Guid versionId, [FromBody] UpdateFeePlanVersionRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeePlanVersionDto>.Ok(await fees.UpdateVersionAsync(versionId, request, CurrentActor!, ct)));

    [HttpDelete("versions/{versionId:guid}")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<IActionResult> DiscardDraft(Guid versionId, CancellationToken ct)
    {
        await fees.DeleteDraftVersionAsync(versionId, CurrentActor!, ct);
        return NoContent();
    }

    [HttpPost("versions/{versionId:guid}/submit")]
    [RequiresPermission(P.FeePlansSubmit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Submit(
        Guid versionId, [FromBody] SubmitFeeVersionRequest request, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(
            await fees.SubmitVersionAsync(versionId, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct)));

    [HttpPost("versions/{versionId:guid}/retire")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeePlanVersionDto>>> Retire(
        Guid versionId, [FromBody] FeeReasonRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeePlanVersionDto>.Ok(await fees.RetireVersionAsync(versionId, request, CurrentActor!, ct)));

    // ── Rules (draft versions only) ──────────────────────────────────────────

    [HttpPost("versions/{versionId:guid}/rules")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeeRuleDto>>> AddRule(
        Guid versionId, [FromBody] UpsertFeeRuleRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeeRuleDto>.Ok(await fees.AddRuleAsync(versionId, request, CurrentActor!, ct)));

    [HttpPut("versions/{versionId:guid}/rules/{ruleId:guid}")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<FeeRuleDto>>> UpdateRule(
        Guid versionId, Guid ruleId, [FromBody] UpsertFeeRuleRequest request, CancellationToken ct)
        => Ok(ApiResponse<FeeRuleDto>.Ok(await fees.UpdateRuleAsync(versionId, ruleId, request, CurrentActor!, ct)));

    [HttpDelete("versions/{versionId:guid}/rules/{ruleId:guid}")]
    [RequiresPermission(P.FeePlansEdit, P.ConfigEdit)]
    public async Task<IActionResult> DeleteRule(Guid versionId, Guid ruleId, CancellationToken ct)
    {
        await fees.DeleteRuleAsync(versionId, ruleId, CurrentActor!, ct);
        return NoContent();
    }
}

/// <summary>Read-only view of Merchant-owned fee assignments (no Admin table, no approval).</summary>
[ApiController]
[Authorize]
[Route("api/v1/admin/fees/assignments")]
public class FeeAssignmentsController(IMerchantFeeAssignmentReader reader) : BaseApiController
{
    [HttpGet]
    [RequiresPermission(P.FeeAssignmentsView, P.ConfigView, P.MerchantsView)]
    public async Task<ActionResult<ApiResponse<JsonElement>>> List(
        [FromQuery] Guid? merchantId, [FromQuery] Guid? feePlanId, [FromQuery] Guid? feePlanVersionId,
        [FromQuery] string? status, [FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
        => Ok(ApiResponse<JsonElement>.Ok(await reader.ListAsync(merchantId, feePlanId, feePlanVersionId, status, page, pageSize, ct)));

    [HttpGet("merchant/{merchantId:guid}")]
    [RequiresPermission(P.FeeAssignmentsView, P.ConfigView, P.MerchantsView)]
    public async Task<ActionResult<ApiResponse<JsonElement>>> ForMerchant(Guid merchantId, CancellationToken ct)
        => Ok(ApiResponse<JsonElement>.Ok(await reader.GetForMerchantAsync(merchantId, ct)));
}

[ApiController]
[Authorize]
[Route("api/v1/admin/fees/overrides")]
public class FeeOverridesController(IMerchantFeeOverrideService overrides) : BaseApiController
{
    [HttpGet]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantFeeOverrideDto>>>> List(
        [FromQuery] Guid? merchantId, [FromQuery] string? status, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<MerchantFeeOverrideDto>>.Ok(await overrides.ListAsync(merchantId, status, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<MerchantFeeOverrideDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<MerchantFeeOverrideDto>.Ok(await overrides.GetAsync(id, ct)));

    [HttpPost]
    [RequiresPermission(P.FeeOverridesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> RequestOverride(
        [FromBody] CreateMerchantFeeOverrideRequest request, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(
            await overrides.RequestAsync(request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct)));

    [HttpPost("{id:guid}/revoke")]
    [RequiresPermission(P.FeeOverridesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<MerchantFeeOverrideDto>>> Revoke(
        Guid id, [FromBody] FeeReasonRequest request, CancellationToken ct)
        => Ok(ApiResponse<MerchantFeeOverrideDto>.Ok(await overrides.RevokeAsync(id, request, CurrentActor!, ct)));
}

[ApiController]
[Authorize]
[Route("api/v1/admin/fees/provider-schedules")]
public class ProviderFeesController(IProviderFeeService providers) : BaseApiController
{
    [HttpGet]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderFeeScheduleDto>>>> List(
        [FromQuery] string? providerCode, [FromQuery] string? status, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderFeeScheduleDto>>.Ok(await providers.ListAsync(providerCode, status, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission(P.FeePlansView, P.ConfigView)]
    public async Task<ActionResult<ApiResponse<ProviderFeeScheduleDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<ProviderFeeScheduleDto>.Ok(await providers.GetAsync(id, ct)));

    [HttpPost]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ProviderFeeScheduleDto>>> Create(
        [FromBody] CreateProviderFeeScheduleRequest request, CancellationToken ct)
    {
        var result = await providers.CreateAsync(request, CurrentActor!, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<ProviderFeeScheduleDto>.Ok(result));
    }

    [HttpPost("{id:guid}/new-version")]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ProviderFeeScheduleDto>>> NewVersion(Guid id, CancellationToken ct)
        => Ok(ApiResponse<ProviderFeeScheduleDto>.Ok(await providers.CreateNewVersionAsync(id, CurrentActor!, ct)));

    [HttpPost("{id:guid}/rules")]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ProviderFeeRuleDto>>> AddRule(
        Guid id, [FromBody] UpsertProviderFeeRuleRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProviderFeeRuleDto>.Ok(await providers.AddRuleAsync(id, request, CurrentActor!, ct)));

    [HttpPut("{id:guid}/rules/{ruleId:guid}")]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ProviderFeeRuleDto>>> UpdateRule(
        Guid id, Guid ruleId, [FromBody] UpsertProviderFeeRuleRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProviderFeeRuleDto>.Ok(await providers.UpdateRuleAsync(id, ruleId, request, CurrentActor!, ct)));

    [HttpDelete("{id:guid}/rules/{ruleId:guid}")]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<IActionResult> DeleteRule(Guid id, Guid ruleId, CancellationToken ct)
    {
        await providers.DeleteRuleAsync(id, ruleId, CurrentActor!, ct);
        return NoContent();
    }

    [HttpPost("{id:guid}/submit")]
    [RequiresPermission(P.ProviderFeesManage, P.ConfigEdit)]
    public async Task<ActionResult<ApiResponse<ApprovalDto>>> Submit(
        Guid id, [FromBody] SubmitFeeVersionRequest request, CancellationToken ct)
        => Ok(ApiResponse<ApprovalDto>.Ok(
            await providers.SubmitAsync(id, request, CurrentActor!, await HttpContext.CallerAsync(ct), RemoteIpAddress, ct)));
}
