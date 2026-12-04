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
[Route(ApiRoutes.MerchantIntegrations)]
public class MerchantIntegrationsController(IMerchantIntegrationService service) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<MerchantIntegrationDto>>>> List([FromQuery] Guid? merchantId, CancellationToken ct)
        => Ok(ApiResponse<IReadOnlyList<MerchantIntegrationDto>>.Ok(await service.ListAsync(merchantId, ct)));

    [HttpPost]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MerchantIntegrationDto>>> Create([FromBody] CreateMerchantIntegrationRequest request, CancellationToken ct)
        => Ok(ApiResponse<MerchantIntegrationDto>.Ok(await service.CreateAsync(request, ct)));

    [HttpGet("{id:guid}")]
    [RequiresPermission("providers.view")]
    public async Task<ActionResult<ApiResponse<MerchantIntegrationDto>>> Get(Guid id, CancellationToken ct)
    {
        var row = await service.GetAsync(id, ct);
        return row is null
            ? NotFound(ApiResponse<MerchantIntegrationDto>.Fail("merchant_integration.not_found", "Merchant integration was not found."))
            : Ok(ApiResponse<MerchantIntegrationDto>.Ok(row));
    }

    [HttpPost("{id:guid}/deactivate")]
    [RequiresPermission("providers.configure")]
    public async Task<ActionResult<ApiResponse<MessageResponse>>> Deactivate(Guid id, CancellationToken ct)
    {
        await service.DeactivateAsync(id, ct);
        return Ok(ApiResponse<MessageResponse>.Ok(new MessageResponse("Merchant integration deactivated.")));
    }
}
