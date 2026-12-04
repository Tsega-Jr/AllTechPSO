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
[Route(ApiRoutes.FeatureFlags)]
public class FeatureFlagsController(IFeatureFlagService featureFlagService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("feature_flags.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<FeatureFlagDto>>>> List(CancellationToken ct)
    {
        var result = await featureFlagService.ListAsync(ct);
        return Ok(ApiResponse<IReadOnlyList<FeatureFlagDto>>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    [RequiresPermission("feature_flags.view")]
    public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await featureFlagService.GetAsync(id, ct);
        return Ok(ApiResponse<FeatureFlagDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("feature_flags.create")]
    public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Create(CreateFeatureFlagRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await featureFlagService.CreateAsync(actor.UserId, request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<FeatureFlagDto>.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("feature_flags.edit")]
    public async Task<ActionResult<ApiResponse<FeatureFlagDto>>> Update(Guid id, UpdateFeatureFlagRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await featureFlagService.UpdateAsync(actor.UserId, id, request, ct);
        return Ok(ApiResponse<FeatureFlagDto>.Ok(result));
    }

    [HttpDelete("{id:guid}")]
    [RequiresPermission("feature_flags.delete")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await featureFlagService.DeleteAsync(actor.UserId, id, ct);
        return NoContent();
    }

    [HttpPut("{id:guid}/overrides")]
    [RequiresPermission("feature_flags.edit")]
    public async Task<ActionResult<ApiResponse<FeatureFlagOverrideDto>>> SetOverride(Guid id, SetFeatureFlagOverrideRequest request, CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await featureFlagService.SetOverrideAsync(actor.UserId, id, request, ct);
        return Ok(ApiResponse<FeatureFlagOverrideDto>.Ok(result));
    }

    [HttpDelete("{id:guid}/overrides/{overrideId:guid}")]
    [RequiresPermission("feature_flags.edit")]
    public async Task<ActionResult> DeleteOverride(Guid id, Guid overrideId, CancellationToken ct)
    {
        var actor = CurrentActor!;
        await featureFlagService.DeleteOverrideAsync(actor.UserId, overrideId, ct);
        return NoContent();
    }
}
