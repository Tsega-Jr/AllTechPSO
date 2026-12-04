using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/ledger")]
public class AdminLedgerController(IAdminPaymentQueryService queries, IAdminPaymentCommandService commands) : BaseApiController
{
    [HttpGet("accounts")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminLedgerAccountDto>>>> Accounts(
        [FromQuery] AdminPageQuery query, [FromQuery] Guid? merchantId, [FromQuery] string? currency, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminLedgerAccountDto>>.Ok(await queries.ListLedgerAccountsAsync(query, merchantId, currency, ct)));

    [HttpGet("accounts/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminLedgerAccountDto>>> Account(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminLedgerAccountDto>.Ok(await queries.GetLedgerAccountAsync(id, ct)));

    [HttpGet("entries")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminLedgerEntryDto>>>> Entries([FromQuery] AdminLedgerEntryFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminLedgerEntryDto>>.Ok(await queries.ListLedgerEntriesAsync(filter, ct)));

    [HttpGet("entries/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminLedgerEntryDto>>> Entry(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminLedgerEntryDto>.Ok(await queries.GetLedgerEntryAsync(id, ct)));

    [HttpGet("transactions/{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminLedgerEntryDto>>>> ForTransaction(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminLedgerEntryDto>>.Ok(await queries.GetLedgerEntriesForTransactionAsync(id, ct)));

    [HttpGet("merchants/{id:guid}/balance")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<MerchantLedgerBalanceDto>>> MerchantBalance(Guid id, [FromQuery] string currency = "ETB", CancellationToken ct = default)
        => Ok(ApiResponse<MerchantLedgerBalanceDto>.Ok(await queries.GetMerchantLedgerBalanceAsync(id, currency, ct)));

    [HttpPost("adjustments")]
    [RequiresPermission("payments.manage")]
    public async Task<ActionResult<ApiResponse<AdminLedgerEntryDto>>> Adjust([FromBody] AdminLedgerAdjustmentRequest request, CancellationToken ct)
        => Ok(ApiResponse<AdminLedgerEntryDto>.Ok(await commands.PostLedgerAdjustmentAsync(request, ActorName, ct)));

    private string ActorName => CurrentActor?.Email is { Length: > 0 } email ? email : CurrentActor?.UserId.ToString() ?? "system";
}
