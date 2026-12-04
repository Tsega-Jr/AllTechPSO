using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.DTOs;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;

namespace AllTech.Payments.Api.Controllers.Admin;

[Authorize]
[Route("api/v1/admin/payment-intents")]
public class AdminPaymentIntentsController(IAdminPaymentQueryService queries) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<PagedResult<AdminPaymentIntentDto>>>> List([FromQuery] AdminTransactionFilter filter, CancellationToken ct)
        => Ok(ApiResponse<PagedResult<AdminPaymentIntentDto>>.Ok(await queries.ListPaymentIntentsAsync(filter, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<AdminPaymentIntentDto>>> Get(Guid id, CancellationToken ct)
        => Ok(ApiResponse<AdminPaymentIntentDto>.Ok(await queries.GetPaymentIntentAsync(id, ct)));

    [HttpGet("{id:guid}/transactions")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTransactionDto>>>> Transactions(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTransactionDto>>.Ok(await queries.GetPaymentIntentTransactionsAsync(id, ct)));

    [HttpGet("{id:guid}/timeline")]
    [RequiresPermission("payments.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<AdminTimelineEventDto>>>> Timeline(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<AdminTimelineEventDto>>.Ok(await queries.GetPaymentIntentTimelineAsync(id, ct)));
}
