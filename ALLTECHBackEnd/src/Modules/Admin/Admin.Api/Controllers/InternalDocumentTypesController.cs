using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

/// <summary>
/// Service-to-service document type catalog. No JWT; callers must send X-Internal-Key.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route(ApiRoutes.InternalDocumentTypes)]
public class InternalDocumentTypesController(
    IDocumentTypeService documentTypes,
    IConfiguration configuration,
    IHostEnvironment environment) : BaseApiController
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? module,
        [FromQuery] bool? activeOnly,
        [FromQuery] DocumentCategory? category,
        CancellationToken ct)
    {
        if (InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) is { } rejected)
            return rejected;

        var result = await documentTypes.ListAsync(module, activeOnly ?? true, category, ct);
        return Ok(ApiResponse<IReadOnlyList<DocumentTypeDto>>.Ok(result));
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        if (InternalApiKey.RejectIfUnauthorized(Request, configuration, environment) is { } rejected)
            return rejected;

        var result = await documentTypes.GetAsync(id, ct);
        return Ok(ApiResponse<DocumentTypeDto>.Ok(result));
    }
}
