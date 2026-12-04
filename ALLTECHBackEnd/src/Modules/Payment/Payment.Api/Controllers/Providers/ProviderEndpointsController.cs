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
[Route(ApiRoutes.ProviderEndpoints)]
public class ProviderEndpointsController(IProviderEndpointService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderEndpointDto>>>> List([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderEndpointDto>>.Ok(await service.ListAsync(providerIntegrationId, ct)));

    [HttpPut("{providerIntegrationId:guid}")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<ProviderEndpointDto>>> Upsert(Guid providerIntegrationId, [FromBody] UpsertProviderEndpointRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProviderEndpointDto>.Ok(await service.UpsertAsync(providerIntegrationId, request, ct)));

    [HttpPost("{id:guid}/deactivate")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Deactivate(Guid id, CancellationToken ct)
    {
        await service.DeactivateAsync(id, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider endpoint deactivated.")));
    }
}
