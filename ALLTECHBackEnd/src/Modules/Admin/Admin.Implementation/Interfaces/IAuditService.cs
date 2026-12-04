namespace AllTech.Admin.Implementation.Interfaces;

public record AuditLogDto(
    Guid Id,
    Guid EventId,
    DateTime OccurredAtUtc,
    string SourceModule,
    string ActorType,
    Guid? ActorId,
    string? ActorName,
    string? ActorRoleSnapshot,
    string Action,
    string? EntityType,
    string? EntityId,
    Guid? MerchantId,
    string Outcome,
    string? ReasonText,
    string? Before,
    string? After,
    string? IpAddress,
    string? CorrelationId,
    Guid? ApprovalId
);

public record IngestAuditEventRequest(
    Guid EventId,
    DateTime OccurredAtUtc,
    string SourceModule,
    string ActorType,
    Guid? ActorId,
    string? ActorName,
    string? ActorRoleSnapshot,
    string Action,
    string? EntityType,
    string? EntityId,
    Guid? MerchantId,
    string Outcome,
    string? ReasonText,
    string? Before,
    string? After,
    string? IpAddress,
    string? UserAgent,
    string? CorrelationId,
    Guid? ApprovalId
);

public record AuditLogFilter(
    string? Search = null,
    string? Module = null,
    string? Action = null,
    string? ActorId = null,
    string? EntityType = null,
    string? EntityId = null,
    string? MerchantId = null,
    string? Outcome = null,
    string? CorrelationId = null,
    DateTime? From = null,
    DateTime? To = null,
    int Page = 1,
    int PageSize = 50
);

public record PagedAuditLogs(
    IReadOnlyList<AuditLogDto> Items,
    int TotalCount,
    int Page,
    int PageSize,
    int TotalPages
);

public interface IAuditService
{
    Task<PagedAuditLogs> ListAsync(AuditLogFilter filter, CancellationToken ct = default);
    Task<AuditLogDto> GetAsync(Guid id, CancellationToken ct = default);
    Task IngestBatchAsync(IReadOnlyList<IngestAuditEventRequest> events, CancellationToken ct = default);
}
