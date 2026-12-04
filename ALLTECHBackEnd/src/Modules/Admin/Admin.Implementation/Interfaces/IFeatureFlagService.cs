using System.ComponentModel.DataAnnotations;

namespace AllTech.Admin.Implementation.Interfaces;

public sealed record FeatureFlagDto(Guid Id, string Code, string Name, string? Description, bool DefaultEnabled, DateTime CreatedAtUtc);
public sealed record FeatureFlagOverrideDto(Guid Id, Guid FlagId, Guid? MerchantId, bool Enabled, DateTime EffectiveFromUtc, DateTime? EffectiveToUtc);

public sealed record CreateFeatureFlagRequest(
    [Required][StringLength(100)] string Code,
    [Required][StringLength(200)] string Name,
    string? Description,
    bool DefaultEnabled = false);

public sealed record UpdateFeatureFlagRequest(
    [Required][StringLength(200)] string Name,
    string? Description,
    bool DefaultEnabled);

public sealed record SetFeatureFlagOverrideRequest(
    Guid? MerchantId,
    bool Enabled,
    DateTime? EffectiveToUtc);

public interface IFeatureFlagService
{
    Task<IReadOnlyList<FeatureFlagDto>> ListAsync(CancellationToken ct = default);
    Task<FeatureFlagDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<FeatureFlagDto> CreateAsync(Guid actorId, CreateFeatureFlagRequest request, CancellationToken ct = default);
    Task<FeatureFlagDto> UpdateAsync(Guid actorId, Guid id, UpdateFeatureFlagRequest request, CancellationToken ct = default);
    Task DeleteAsync(Guid actorId, Guid id, CancellationToken ct = default);
    Task<FeatureFlagOverrideDto> SetOverrideAsync(Guid actorId, Guid flagId, SetFeatureFlagOverrideRequest request, CancellationToken ct = default);
    Task DeleteOverrideAsync(Guid actorId, Guid overrideId, CancellationToken ct = default);
}
