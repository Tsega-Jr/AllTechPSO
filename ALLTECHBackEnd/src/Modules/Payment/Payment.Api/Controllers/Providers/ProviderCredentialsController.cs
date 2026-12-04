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
[Route(ApiRoutes.ProviderCredentials)]
public class ProviderCredentialsController(IProviderCredentialService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ProviderCredentialDto>>>> List([FromQuery] Guid providerIntegrationId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<ProviderCredentialDto>>.Ok(await service.ListAsync(providerIntegrationId, ct)));

    [HttpPost]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Create([FromBody] CreateProviderCredentialRequest request, CancellationToken ct)
    {
        await service.CreateAsync(request, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider credential stored encrypted.")));
    }

    [HttpPost("{id:guid}/rotate")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Rotate(Guid id, [FromBody] RotateProviderCredentialRequest request, CancellationToken ct)
    {
        await service.RotateAsync(id, request, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider credential rotated.")));
    }

    [HttpPost("{id:guid}/deactivate")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Deactivate(Guid id, CancellationToken ct)
    {
        await service.DeactivateAsync(id, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Provider credential deactivated.")));
    }
}
