using Microsoft.EntityFrameworkCore;
using Npgsql;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Shared.Enums;
using AllTech.Shared.Exceptions;

namespace AllTech.Admin.Implementation.Services;

public class DocumentTypeService(AdminDbContext db) : IDocumentTypeService
{
    private static readonly HashSet<string> AllowedModules =
        new(StringComparer.OrdinalIgnoreCase) { "merchant", "identity", "payment", "admin", "shared" };

    public static readonly HashSet<string> SupportedExtensions =
        new(StringComparer.OrdinalIgnoreCase) { "pdf", "csv", "jpg", "png" };

    public IReadOnlyList<DocumentCategoryOptionDto> ListCategories()
        => Enum.GetValues<DocumentCategory>()
            .Select(c => new DocumentCategoryOptionDto(c, CategoryLabel(c)))
            .ToList();

    public async Task<IReadOnlyList<DocumentTypeDto>> ListAsync(
        string? module,
        bool? activeOnly,
        DocumentCategory? category = null,
        CancellationToken ct = default)
    {
        var query = db.DocumentTypes.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(module))
        {
            var normalized = module.Trim().ToLowerInvariant();
            query = query.Where(d => d.Module == normalized);
        }

        if (activeOnly == true)
            query = query.Where(d => d.IsActive);

        if (category is not null)
            query = query.Where(d => d.DocumentCategory == category);

        var rows = await query
            .OrderBy(d => d.Module)
            .ThenBy(d => d.Name)
            .ToListAsync(ct);

        return rows.Select(ToDto).ToList();
    }

    public async Task<DocumentTypeDto> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.DocumentTypes.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct)
                  ?? throw NotFound();
        return ToDto(row);
    }

    public async Task<DocumentTypeDto> CreateAsync(CreateDocumentTypeRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException(400, "document_type.name_required", "Name is required.");
        if (string.IsNullOrWhiteSpace(request.Module))
            throw new DomainException(400, "document_type.module_required", "Module is required.");
        var category = RequireCategory(request.DocumentCategory);
        if (request.MaxFileSizeBytes <= 0)
            throw new DomainException(400, "document_type.invalid_max_file_size", "Max file size must be greater than 0 MB.");

        var name = request.Name.Trim();
        await EnsureNameAvailableAsync(name, excludeId: null, ct);

        var exts = NormalizeList(request.AllowedExtensions);
        ValidateExtensions(exts);

        var now = DateTime.UtcNow;
        var row = new DocumentType
        {
            Name = name,
            Module = NormalizeModule(request.Module),
            DocumentCategory = category,
            AllowedExtensions = exts,
            AllowedMimeTypes = ResolveMimeTypes(request.AllowedMimeTypes, request.AllowedExtensions),
            MaxFileSizeBytes = request.MaxFileSizeBytes,
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            IsActive = request.IsActive,
            IsRequired = request.IsRequired,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

        db.DocumentTypes.Add(row);
        await SaveUniqueAsync(() => db.SaveChangesAsync(ct), row.Name);
        return ToDto(row);
    }

    public async Task<DocumentTypeDto> UpdateAsync(Guid id, UpdateDocumentTypeRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException(400, "document_type.name_required", "Name is required.");
        if (string.IsNullOrWhiteSpace(request.Module))
            throw new DomainException(400, "document_type.module_required", "Module is required.");
        var category = RequireCategory(request.DocumentCategory);
        if (request.MaxFileSizeBytes <= 0)
            throw new DomainException(400, "document_type.invalid_max_file_size", "Max file size must be greater than 0 MB.");

        var exts = NormalizeList(request.AllowedExtensions);
        ValidateExtensions(exts);

        var row = await db.DocumentTypes.FirstOrDefaultAsync(d => d.Id == id, ct)
                  ?? throw NotFound();

        var name = request.Name.Trim();
        await EnsureNameAvailableAsync(name, excludeId: id, ct);

        row.Name = name;
        row.Module = NormalizeModule(request.Module);
        row.DocumentCategory = category;
        row.AllowedExtensions = exts;
        row.AllowedMimeTypes = ResolveMimeTypes(request.AllowedMimeTypes, request.AllowedExtensions);
        row.MaxFileSizeBytes = request.MaxFileSizeBytes;
        row.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        row.IsActive = request.IsActive;
        row.IsRequired = request.IsRequired;
        row.UpdatedAtUtc = DateTime.UtcNow;

        await SaveUniqueAsync(() => db.SaveChangesAsync(ct), row.Name);
        return ToDto(row);
    }

    public async Task<DocumentTypeDto> DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.DocumentTypes.FirstOrDefaultAsync(d => d.Id == id, ct)
                  ?? throw NotFound();

        row.IsActive = false;
        row.UpdatedAtUtc = DateTime.UtcNow;

        await db.SaveChangesAsync(ct);
        return ToDto(row);
    }

    private async Task EnsureNameAvailableAsync(string name, Guid? excludeId, CancellationToken ct)
    {
        var lowered = name.ToLower();
        if (await db.DocumentTypes.AnyAsync(d => d.Id != excludeId && d.Name.ToLower() == lowered, ct))
            throw NameExists(name);
    }

    private static DocumentCategory RequireCategory(DocumentCategory? category)
    {
        if (category is null)
            throw new DomainException(400, "document_type.category_required", "Document category is required.");
        if (!Enum.IsDefined(category.Value))
            throw new DomainException(400, "document_type.invalid_category", "Document category is not valid.");
        return category.Value;
    }

    private static string CategoryLabel(DocumentCategory category) => category switch
    {
        DocumentCategory.KybVerification => "KYB Verification",
        DocumentCategory.Settlement => "Settlement",
        _ => category.ToString()
    };

    private static string NormalizeModule(string module)
    {
        var value = module.Trim().ToLowerInvariant();
        if (!AllowedModules.Contains(value))
            throw new DomainException(400, "document_type.invalid_module", "Module must be merchant, identity, payment, admin, or shared.");
        return value;
    }

    private static void ValidateExtensions(IReadOnlyList<string> exts)
    {
        if (exts.Count == 0)
        {
            throw new DomainException(400, "document_type.invalid_allowed_extensions", "At least one file extension is required.");
        }

        foreach (var ext in exts)
        {
            if (!SupportedExtensions.Contains(ext))
            {
                throw new DomainException(
                    400,
                    "document_type.invalid_allowed_extensions",
                    $"File extension '{ext}' is not supported. Allowed extensions are: {string.Join(", ", SupportedExtensions)}.");
            }
        }
    }

    private static List<string> NormalizeList(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
            return [];

        return values
            .Select(v =>
            {
                var clean = v.Trim().TrimStart('.').ToLowerInvariant();
                return clean == "jpeg" ? "jpg" : clean;
            })
            .Where(v => v.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static List<string> ResolveMimeTypes(IReadOnlyList<string>? mimeTypes, IReadOnlyList<string>? extensions)
    {
        var list = NormalizeList(mimeTypes);
        if (list.Count > 0)
            return list;

        if (extensions is null || extensions.Count == 0)
            return [];

        var resolved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var ext in extensions.Select(e => e.Trim().TrimStart('.').ToLowerInvariant()))
        {
            var clean = ext == "jpeg" ? "jpg" : ext;
            var mime = clean switch
            {
                "pdf" => "application/pdf",
                "csv" => "text/csv",
                "jpg" => "image/jpeg",
                "png" => "image/png",
                _ => $"application/{clean}"
            };
            resolved.Add(mime);
        }
        return resolved.ToList();
    }

    private static DocumentTypeDto ToDto(DocumentType d)
        => new(
            d.Id,
            d.Name,
            d.Module,
            d.DocumentCategory,
            d.AllowedExtensions,
            d.AllowedMimeTypes,
            d.MaxFileSizeBytes,
            d.IsActive,
            d.IsRequired,
            d.Description,
            d.CreatedAtUtc,
            d.UpdatedAtUtc ?? d.CreatedAtUtc);

    private static async Task SaveUniqueAsync(Func<Task> save, string name)
    {
        try { await save(); }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException pg && pg.SqlState == "23505")
        {
            throw NameExists(name);
        }
    }

    private static DomainException NameExists(string name)
        => new(400, "document_type.name_exists", $"A document type named '{name}' already exists.");

    private static DomainException NotFound()
        => new(404, "document_type.not_found", "Document type was not found.");
}
