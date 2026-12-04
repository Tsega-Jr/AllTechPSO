namespace AllTech.Admin.Infrastructure.Models;

/// <summary>
/// Key/value system configuration. key is the primary key (TEXT PK per arch doc).
/// Value is stored as JSON string. No UUID PK — key IS the identity.
/// </summary>
public class SystemSetting
{
    public string Key { get; set; } = string.Empty;
    /// <summary>JSON value.</summary>
    public string Value { get; set; } = "{}";
    public string? Description { get; set; }
    /// <summary>Logical grouping, e.g. General, Security, Payment, Fees.</summary>
    public string Module { get; set; } = "General";
    /// <summary>When true the value is masked in API responses.</summary>
    public bool IsSensitive { get; set; }
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
    public Guid? UpdatedBy { get; set; }
}