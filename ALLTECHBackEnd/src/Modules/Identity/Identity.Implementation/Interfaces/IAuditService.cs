using AllTech.Shared.Http;
using AllTech.Identity.Implementation.DTOs;

namespace AllTech.Identity.Implementation.Interfaces;

public sealed record AuditLogDto(
    long Id,
    Guid? ActorId,
    string? ActorName,
    string? ActorType,
    string Action,
    string? ResourceType,
    Guid? ResourceId,
    string? Before,
    string? After,
    string? IpAddress,
    string? UserAgent,
    string? TraceId,
    Guid? MerchantId,
    DateTime OccurredAtUtc);

public interface IAuditService
{
    Task WriteAsync(
        string action,
        Actor? actor,
        Guid? targetId,
        string? targetType,
        string? detail,
        string? ipAddress = null,
        CancellationToken ct = default);

    Task<PagedResult<AuditLogDto>> ListAsync(
        int page,
        int pageSize,
        string? search,
        string? actorType,
        string? resourceType,
        CancellationToken ct = default);
}