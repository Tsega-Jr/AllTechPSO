namespace AllTech.Shared.Audit;

/// <summary>
/// Implemented per-module. Writes an AuditEvent to the module's local outbox
/// (or directly to the central store in the Identity module which hosts the table).
/// </summary>
public interface IAuditWriter
{
    Task WriteAsync(AuditEvent evt, CancellationToken ct = default);
}
