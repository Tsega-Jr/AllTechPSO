using System.ComponentModel.DataAnnotations;

namespace AllTech.Admin.Implementation.Interfaces;

public sealed record OperationalAlertDto(
    Guid Id, string AlertType, string Severity, string? Source,
    string Message, string? Payload, string Status,
    DateTime CreatedAtUtc, DateTime? ResolvedAtUtc);

public sealed record AcknowledgeAlertRequest(string? Note);
public sealed record ResolveAlertRequest(string? Note);

public sealed record CreateAlertRequest(
    [Required][StringLength(100)] string AlertType,
    [Required] string Severity,
    string? Source,
    [Required] string Message,
    string? Payload);

public interface IOperationalAlertService
{
    Task<IReadOnlyList<OperationalAlertDto>> ListAsync(string? status, string? severity, CancellationToken ct = default);
    Task<OperationalAlertDto> GetAsync(Guid id, CancellationToken ct = default);
    Task<OperationalAlertDto> CreateAsync(Guid actorId, CreateAlertRequest request, CancellationToken ct = default);
    Task<OperationalAlertDto> AcknowledgeAsync(Guid actorId, Guid id, AcknowledgeAlertRequest request, CancellationToken ct = default);
    Task<OperationalAlertDto> ResolveAsync(Guid actorId, Guid id, ResolveAlertRequest request, CancellationToken ct = default);
}
