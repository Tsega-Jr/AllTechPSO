namespace AllTech.Shared.Audit;

public record AuditEvent(
    string Module,
    string Action,
    string? TargetType,
    string? TargetId,
    Guid? ActorId,
    string? ActorEmail,
    string? IpAddress,
    string? Before,
    string? After,
    string? TraceId,
    DateTimeOffset OccurredAtUtc
);
