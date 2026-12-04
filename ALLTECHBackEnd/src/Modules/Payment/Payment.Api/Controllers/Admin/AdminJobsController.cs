using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin")]
public class AdminJobsController(IAdminPaymentQueryService queries) : BaseApiController
{
    [HttpGet("jobs")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobDto>>>> Jobs(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobDto>>.Ok(await queries.ListJobsAsync(ct)));

    [HttpGet("jobs/failed")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobExecutionDto>>>> Failed(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobExecutionDto>>.Ok(await queries.ListFailedJobsAsync(ct)));

    [HttpGet("jobs/{id}")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<AdminJobDto>>> Job(string id, CancellationToken ct)
        => Ok(ApiResponse<AdminJobDto>.Ok(await queries.GetJobAsync(id, ct)));

    [HttpGet("jobs/{id}/executions")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobExecutionDto>>>> Executions(string id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobExecutionDto>>.Ok(await queries.GetJobExecutionsAsync(id, ct)));

    [HttpGet("payout-schedules")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobDto>>>> PayoutSchedules(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobDto>>.Ok(await queries.ListPayoutSchedulesAsync(ct)));

    [HttpGet("payout-schedules/{id}")]
    [RequiresPermission("settlement.view")]
    public ActionResult<ApiResponse<AdminJobDto>> PayoutSchedule(string id) => ScheduleUnsupported<AdminJobDto>();

    [HttpPost("payout-schedules")]
    [RequiresPermission("settlement.manage")]
    public IActionResult CreatePayoutSchedule() => ScheduleUnsupported();

    [HttpPut("payout-schedules/{id}")]
    [RequiresPermission("settlement.manage")]
    public IActionResult UpdatePayoutSchedule(string id) => ScheduleUnsupported();

    [HttpPost("payout-schedules/{id}/pause")]
    [RequiresPermission("settlement.manage")]
    public IActionResult PausePayoutSchedule(string id) => ScheduleUnsupported();

    [HttpPost("payout-schedules/{id}/resume")]
    [RequiresPermission("settlement.manage")]
    public IActionResult ResumePayoutSchedule(string id) => ScheduleUnsupported();

    [HttpPost("payout-schedules/{id}/cancel")]
    [RequiresPermission("settlement.manage")]
    public IActionResult CancelPayoutSchedule(string id) => ScheduleUnsupported();

    [HttpGet("settlement-schedules")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobDto>>>> SettlementSchedules(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobDto>>.Ok(await queries.ListSettlementSchedulesAsync(ct)));

    [HttpGet("reconciliation-schedules")]
    [RequiresPermission("settlement.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminJobDto>>>> ReconciliationSchedules(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminJobDto>>.Ok(await queries.ListReconciliationSchedulesAsync(ct)));

    private static IActionResult ScheduleUnsupported() =>
        throw new DomainException(StatusCodes.Status501NotImplemented, "schedule.not_supported",
            "Payment.Api has no durable scheduler. NightlySettlementJob and PaymentOutboxProcessor are hosted services with code-configured timing.");

    private static ActionResult<ApiResponse<T>> ScheduleUnsupported<T>()
    {
        ScheduleUnsupported();
        throw new InvalidOperationException();
    }
}
