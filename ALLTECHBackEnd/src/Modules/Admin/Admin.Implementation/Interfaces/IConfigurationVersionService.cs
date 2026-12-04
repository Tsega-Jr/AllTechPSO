using System.ComponentModel.DataAnnotations;

namespace AllTech.Admin.Implementation.Interfaces;

public sealed record ConfigurationVersionDto(
    Guid Id, string ConfigKey, Guid? MerchantId, int Version,
    string Value, string Status, Guid? ApprovedBy, DateTime? ApprovedAtUtc,
    DateTime? EffectiveFromUtc, Guid? CreatedBy, DateTime CreatedAtUtc);

public sealed record CreateConfigurationVersionRequest(
    [Required][StringLength(256)] string ConfigKey,
    Guid? MerchantId,
    [Required] string Value);

public sealed record ApproveConfigurationVersionRequest(DateTime? EffectiveFromUtc);

public interface IConfigurationVersionService
{
    Task<IReadOnlyList<ConfigurationVersionDto>> ListAsync(string? configKey, Guid? merchantId, CancellationToken ct = default);
    Task<ConfigurationVersionDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<ConfigurationVersionDto> CreateAsync(Guid actorId, CreateConfigurationVersionRequest request, CancellationToken ct = default);
    Task<ConfigurationVersionDto> ApproveAsync(Guid actorId, Guid id, ApproveConfigurationVersionRequest request, CancellationToken ct = default);
    Task<ConfigurationVersionDto> RetireAsync(Guid actorId, Guid id, CancellationToken ct = default);
}
