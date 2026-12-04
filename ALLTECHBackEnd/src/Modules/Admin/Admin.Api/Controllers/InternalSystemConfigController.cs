using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route(ApiRoutes.InternalSystemConfig)]
public class InternalSystemConfigController(
    ISystemConfigService systemConfig,
    IConfiguration configuration,
    IHostEnvironment environment) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? module,
        [FromQuery] string? prefix,
        CancellationToken ct)
    {
        if (InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) is { } rejected)
            return rejected;

        var result = await systemConfig.ListRawAsync(module, prefix, ct);
        return Ok(ApiResponse<IReadOnlyList<SystemSettingDto>>.Ok(result));
    }

    [HttpGet("{*key}")]
    public async Task<IActionResult> Get(string key, CancellationToken ct)
    {
        if (InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) is { } rejected)
            return rejected;

        var normalized = Uri.UnescapeDataString(key ?? string.Empty).Trim().Trim('/');
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return NotFound(ApiResponse<SystemSettingDto>.Fail(
                "system_setting.not_found",
                "Setting key is required."));
        }

        var result = await systemConfig.GetRawAsync(normalized, ct);
        if (result is null)
        {
            return NotFound(ApiResponse<SystemSettingDto>.Fail(
                "system_setting.not_found",
                $"Setting '{normalized}' was not found."));
        }

        return Ok(ApiResponse<SystemSettingDto>.Ok(result));
    }
}
