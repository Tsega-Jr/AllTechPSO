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
[Route(ApiRoutes.ProviderCapabilities)]
public class ProviderCapabilitiesController(IProviderCapabilityService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderCapabilityDto>>>> List([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderCapabilityDto>>.Ok(await service.ListAsync(providerIntegrationId, ct)));

    [HttpPut("{providerIntegrationId:guid}")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Set(Guid providerIntegrationId, [FromBody] SetProviderCapabilityRequest request, CancellationToken ct)
    {
        await service.SetAsync(providerIntegrationId, request, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider capability updated.")));
    }
}
