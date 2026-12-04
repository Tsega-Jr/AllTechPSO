using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/transactions")]
public class AdminTransactionsController(IAdminPaymentQueryService queries) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminTransactionDto>>>> List([FromQuery] AdminTransactionFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminTransactionDto>>.Ok(await queries.ListTransactionsAsync(filter, ct)));

    [HttpGet("attempts")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminPaymentAttemptListDto>>>> ListAttempts(
        [FromQuery] AdminPaymentAttemptFilter filter,
        CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminPaymentAttemptListDto>>.Ok(
            await queries.ListPaymentAttemptsAsync(filter, ct)));

    [HttpGet("export")]
    [RequiresPermission("payments.view")]
    public async Task Export([FromQuery] AdminTransactionFilter filter, CancellationToken ct)
    {
        Response.ContentType = "text/csv; charset=utf-8";
        Response.Headers.ContentDisposition = "attachment; filename=transactions.csv";
        await queries.ExportTransactionsAsync(filter, Response.Body, ct);
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminTransactionDetailDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminTransactionDetailDto>.Ok(await queries.GetTransactionAsync(id, ct)));

    [HttpGet("{id:guid}/attempts")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminPaymentAttemptDto>>>> Attempts(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminPaymentAttemptDto>>.Ok(await queries.GetTransactionAttemptsAsync(id, ct)));

    [HttpGet("{id:guid}/ledger-entries")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminLedgerEntryDto>>>> LedgerEntries(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminLedgerEntryDto>>.Ok(await queries.GetTransactionLedgerEntriesAsync(id, ct)));

    [HttpGet("{id:guid}/timeline")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTimelineEventDto>>>> Timeline(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTimelineEventDto>>.Ok(await queries.GetTransactionTimelineAsync(id, ct)));

    [HttpGet("{id:guid}/refunds")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminRefundDto>>>> Refunds(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminRefundDto>>.Ok(await queries.GetTransactionRefundsAsync(id, ct)));
}
