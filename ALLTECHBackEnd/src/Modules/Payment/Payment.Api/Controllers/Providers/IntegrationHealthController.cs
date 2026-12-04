using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Payments.Api.Controllers.Providers;

[Authorize]
[Route(ApiRoutes.IntegrationHealth)]
public class IntegrationHealthController(IIntegrationHealthService service) : BaseApiController
{
    [HttpGet("providers")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<IntegrationHealthDto>>>> ListProviders(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<IntegrationHealthDto>>.Ok(await service.ListProviderHealthAsync(ct)));

    [HttpGet("merchants")]
    [RequiresPermission("integration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<IntegrationHealthDto>>>> ListMerchants(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<IntegrationHealthDto>>.Ok(await service.ListMerchantHealthAsync(ct)));

    [HttpPost("{id:guid}/check")]
    [RequiresPermission("integration.manage")]
    public async Task<ActionResult<ApiResponse<IntegrationHealthDto>>> RunCheck(Guid id, CancellationToken ct)
        => Ok(ApiResponse<IntegrationHealthDto>.Ok(await service.RunCheckAsync(id, ct)));
}
