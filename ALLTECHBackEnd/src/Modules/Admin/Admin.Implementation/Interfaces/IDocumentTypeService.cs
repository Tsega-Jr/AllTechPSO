using System.ComponentModel.DataAnnotations;
using AllTech.Shared.Enums;

namespace AllTech.Admin.Implementation.Interfaces;

public sealed record DocumentTypeDto(
    Guid Id,
    string Name,
    string Module,
    DocumentCategory DocumentCategory,
    IReadOnlyList<string> AllowedExtensions,
    IReadOnlyList<string> AllowedMimeTypes,
    long MaxFileSizeBytes,
    bool IsActive,
    bool IsRequired,
    string? Description,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc);

public sealed record DocumentCategoryOptionDto(
    DocumentCategory Value,
    string Label);

public sealed record CreateDocumentTypeRequest(
    [Required][StringLength(150)] string Name,
    [Required][StringLength(50)] string Module,
    [Required] DocumentCategory? DocumentCategory,
    IReadOnlyList<string>? AllowedExtensions,
    IReadOnlyList<string>? AllowedMimeTypes,
    [Range(1, long.MaxValue)] long MaxFileSizeBytes,
    string? Description,
    bool IsActive = true,
    bool IsRequired = true);

public sealed record UpdateDocumentTypeRequest(
    [Required][StringLength(150)] string Name,
    [Required][StringLength(50)] string Module,
    [Required] DocumentCategory? DocumentCategory,
    IReadOnlyList<string>? AllowedExtensions,
    IReadOnlyList<string>? AllowedMimeTypes,
    [Range(1, long.MaxValue)] long MaxFileSizeBytes,
    string? Description,
    bool IsActive,
    bool IsRequired = true);

public interface IDocumentTypeService
{
    IReadOnlyList<DocumentCategoryOptionDto> ListCategories();
    Task<IReadOnlyList<DocumentTypeDto>> ListAsync(string? module, bool? activeOnly, DocumentCategory? category = null, CancellationToken ct = default);
    Task<DocumentTypeDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<DocumentTypeDto> CreateAsync(CreateDocumentTypeRequest request, CancellationToken ct = default);
    Task<DocumentTypeDto> UpdateAsync(Guid id, UpdateDocumentTypeRequest request, CancellationToken ct = default);
    Task<DocumentTypeDto> DeactivateAsync(Guid id, CancellationToken ct = default);
}
