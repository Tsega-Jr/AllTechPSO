using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Merchants.Implementation.Developer.DTOs;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Merchants.Api.Controllers.Developer;

[Authorize]
[ApiController]
[Route("api/v1/merchants/me/sandbox")]
[Route(ApiRoutes.Sandbox)]
public class SandboxController(ISandboxService sandboxService) : BaseApiController
{
    [HttpPost("execute")]
    [RequiresPermission("merchant.sandbox.use")]
    public async Task<ActionResult<ApiResponse<SandboxResponse>>> Execute(
        [FromBody] SandboxRequest request,
        CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await sandboxService.ExecuteAsync(tenantUserId, request, ct);
        return Ok(ApiResponse<SandboxResponse>.Ok(result));
    }

    [HttpGet("account")]
    [RequiresPermission("merchant.sandbox.use")]
    public async Task<ActionResult<ApiResponse<SandboxAccountDto>>> GetAccount(CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await sandboxService.GetAccountAsync(tenantUserId, ct);
        return Ok(ApiResponse<SandboxAccountDto>.Ok(result));
    }

    [HttpGet("transactions")]
    [RequiresPermission("merchant.sandbox.use")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SandboxTransactionDto>>>> ListTransactions(CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await sandboxService.ListTransactionsAsync(tenantUserId, ct);
        return Ok(ApiResponse<IReadOnlyList<SandboxTransactionDto>>.Ok(result));
    }

    [HttpPost("reset")]
    [HttpPost("reset-data")]
    [RequiresPermission("merchant.sandbox.use")]
    public async Task<ActionResult<ApiResponse<ResetSandboxResultDto>>> ResetSandboxData(CancellationToken ct = default)
    {
        var tenantUserId = CurrentActor?.UserId ?? Guid.Empty;
        var result = await sandboxService.ResetSandboxDataAsync(tenantUserId, ct);
        return Ok(ApiResponse<ResetSandboxResultDto>.Ok(result));
    }
}