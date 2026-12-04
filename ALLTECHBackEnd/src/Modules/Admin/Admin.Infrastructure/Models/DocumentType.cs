using AllTech.Shared.Enums;
using AllTech.Shared.Models;

namespace AllTech.Admin.Infrastructure.Models;

public class DocumentType : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public DocumentCategory DocumentCategory { get; set; }
    public List<string> AllowedExtensions { get; set; } = [];
    public List<string> AllowedMimeTypes { get; set; } = [];
    public long MaxFileSizeBytes { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsRequired { get; set; } = true;
    public string? Description { get; set; }
}
