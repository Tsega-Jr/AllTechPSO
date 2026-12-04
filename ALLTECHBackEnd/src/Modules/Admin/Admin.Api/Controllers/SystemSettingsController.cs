using System.ComponentModel.DataAnnotations;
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
[Route(ApiRoutes.SystemSettings)]
public class SystemSettingsController(ISystemConfigService systemConfigService) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<SystemSettingDto>>>> List(
        [FromQuery] string? module,
        CancellationToken ct)
    {
        var result = await systemConfigService.ListAsync(module, ct);
        return Ok(ApiResponse<IReadOnlyList<SystemSettingDto>>.Ok(result));
    }

    [HttpGet("{key}")]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<SystemSettingDto>>> Get(string key, CancellationToken ct)
    {
        var result = await systemConfigService.GetAsync(key, ct);
        return Ok(ApiResponse<SystemSettingDto?>.Ok(result));
    }

    [HttpPut("{key}")]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<SystemSettingDto>>> Upsert(
        string key,
        UpsertSystemSettingRequest request,
        CancellationToken ct)
    {
        var actor = CurrentActor!;
        var result = await systemConfigService.UpsertAsync(key, request.Value, request.Description, request.Module, request.IsSensitive, actor.UserId, ct);
        return Ok(ApiResponse<SystemSettingDto>.Ok(result));
    }

    [HttpDelete("{key}")]
    [RequiresPermission("system_settings.delete")]
    public async Task<ActionResult> Delete(string key, CancellationToken ct)
    {
        await systemConfigService.DeleteAsync(key, ct);
        return NoContent();
    }
}

public sealed record UpsertSystemSettingRequest(
    [Required] string Value,
    string? Description,
    string? Module,
    bool? IsSensitive);
