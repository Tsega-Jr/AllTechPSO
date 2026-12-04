using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Shared.ApiResponse;
using AllTech.Shared.Authorization;
using AllTech.Shared.Enums;
using AllTech.Shared.Http;
using AllTech.Shared.Routing;

namespace AllTech.Admin.Api.Controllers;

[ApiController]
[Authorize]
[Route(ApiRoutes.DocumentTypes)]
[Route("api/v1/admin/document-types")]
public class DocumentTypesController(IDocumentTypeService documentTypes) : BaseApiController
{
    [HttpGet]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<IReadOnlyList<DocumentTypeDto>>>> List(
        [FromQuery] string? module,
        [FromQuery] bool? activeOnly,
        [FromQuery] DocumentCategory? category,
        CancellationToken ct)
    {
        var result = await documentTypes.ListAsync(module, activeOnly, category, ct);
        return Ok(ApiResponse<IReadOnlyList<DocumentTypeDto>>.Ok(result));
    }

    [HttpGet("categories")]
    [RequiresPermission("system_settings.view")]
    public ActionResult<ApiResponse<IReadOnlyList<DocumentCategoryOptionDto>>> ListCategories()
        => Ok(ApiResponse<IReadOnlyList<DocumentCategoryOptionDto>>.Ok(documentTypes.ListCategories()));

    [HttpGet("{id:guid}")]
    [RequiresPermission("system_settings.view")]
    public async Task<ActionResult<ApiResponse<DocumentTypeDto>>> Get(Guid id, CancellationToken ct)
    {
        var result = await documentTypes.GetAsync(id, ct);
        return Ok(ApiResponse<DocumentTypeDto>.Ok(result));
    }

    [HttpPost]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<DocumentTypeDto>>> Create(
        CreateDocumentTypeRequest request,
        CancellationToken ct)
    {
        var result = await documentTypes.CreateAsync(request, ct);
        return CreatedAtAction(nameof(Get), new { id = result.Id }, ApiResponse<DocumentTypeDto>.Ok(result));
    }

    [HttpPut("{id:guid}")]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<DocumentTypeDto>>> Update(
        Guid id,
        UpdateDocumentTypeRequest request,
        CancellationToken ct)
    {
        var result = await documentTypes.UpdateAsync(id, request, ct);
        return Ok(ApiResponse<DocumentTypeDto>.Ok(result));
    }

    [HttpPost("{id:guid}/deactivate")]
    [HttpPatch("{id:guid}/deactivate")]
    [RequiresPermission("system_settings.edit")]
    public async Task<ActionResult<ApiResponse<DocumentTypeDto>>> Deactivate(Guid id, CancellationToken ct)
    {
        var result = await documentTypes.DeactivateAsync(id, ct);
        return Ok(ApiResponse<DocumentTypeDto>.Ok(result));
    }
}
