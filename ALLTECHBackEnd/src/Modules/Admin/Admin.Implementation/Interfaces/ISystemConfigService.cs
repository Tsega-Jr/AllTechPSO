namespace AllTech.Admin.Implementation.Interfaces;

public sealed record SystemSettingDto(
    string Key,
    string Value,
    string? Description,
    string Module,
    bool IsSensitive,
    DateTime UpdatedAtUtc,
    Guid? UpdatedBy);

public interface ISystemConfigService
{
    Task<IReadOnlyList<SystemSettingDto>> ListAsync(string? module = null, CancellationToken ct = default);
    Task<SystemSettingDto?> GetAsync(string key, CancellationToken ct = default);
    Task<IReadOnlyList<SystemSettingDto>> ListRawAsync(string? module = null, string? prefix = null, CancellationToken ct = default);
    Task<SystemSettingDto?> GetRawAsync(string key, CancellationToken ct = default);
    Task<SystemSettingDto> UpsertAsync(string key, string value, string? description, string? module, bool? isSensitive, Guid? updatedBy, CancellationToken ct = default);
    Task DeleteAsync(string key, CancellationToken ct = default);
}