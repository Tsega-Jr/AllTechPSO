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
[Route(ApiRoutes.ProviderIntegrations)]
public class ProviderIntegrationsController(IProviderIntegrationService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderIntegrationDto>>>> List(CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderIntegrationDto>>.Ok(await service.ListAsync(ct)));

    [HttpPost]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<ProviderIntegrationDto>>> Create([FromBody] CreateProviderIntegrationRequest request, CancellationToken ct)
        => Ok(ApiResponse<ProviderIntegrationDto>.Ok(await service.CreateAsync(request, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<ProviderIntegrationDto>>> Get(Guid id, CancellationToken ct)
    {
        var row = await service.GetAsync(id, ct);
        return row is null
            ? NotFound(ApiResponse<ProviderIntegrationDto>.Fail("provider.not_found", "Provider integration was not found."))
            : Ok(ApiResponse<ProviderIntegrationDto>.Ok(row));
    }

    [HttpPost("{id:guid}/deactivate")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Deactivate(Guid id, CancellationToken ct)
    {
        await service.DeactivateAsync(id, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider integration deactivated.")));
    }
}
