using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.ConfigurationVersions)]
public class ConfigurationVersionsController(IConfigurationVersionService configVersionService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("configuration.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<ConfigurationVersionDto>>>> List(
        [FromQuery] string? configKey,
        [FromQuery] Guid? merchantId,
        CancellationToken ct)
    {
        var result = await configVersionService.ListAsync(configKey, merchantId, ct);
        return Ok(ApiResponse<IReadOnlyList<ConfigurationVersionDto>>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("configuration.view")]
    public async Task<ActionResult<ApiResponse<ConfigurationVersionDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await configVersionService.GetAsync(id, ct);
        return Ok(ApiResponse<ConfigurationVersionDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("configuration.create")]
    public async Task<ActionResult<ApiResponse<ConfigurationVersionDto>>> Create(CreateConfigurationVersionRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await configVersionService.CreateAsync(actor.UserId, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<ConfigurationVersionDto>.Ok(result));
    }

    [HttpPost("{id:guid}/approve")]
    [RequiresPermission("configuration.approve")]
    public async Task<ActionResult<ApiResponse<ConfigurationVersionDto>>> Approve(Guid id, ApproveConfigurationVersionRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await configVersionService.ApproveAsync(actor.UserId, id, request, ct);
        return Ok(ApiResponse<ConfigurationVersionDto>.Ok(result));
    }

    [HttpPost("{id:guid}/retire")]
    [RequiresPermission("configuration.edit")]
    public async Task<ActionResult<ApiResponse<ConfigurationVersionDto>>> Retire(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await configVersionService.RetireAsync(actor.UserId, id, ct);
        return Ok(ApiResponse<ConfigurationVersionDto>.Ok(result));
    }
}
