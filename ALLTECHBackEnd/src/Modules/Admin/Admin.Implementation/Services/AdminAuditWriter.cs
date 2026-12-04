using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;

namespace AllTech.Admin.Implementation.Services;

/// <summary>
/// Records Admin's own staff actions in <c>audit_logs</c>. Entries are only added to the
/// context; they are saved by the caller's SaveChanges so the audit row and the change
/// commit together.
/// </summary>
public interface IAdminAuditWriter
{
    void Record(
        string action,
        Guid? actorId,
        string? actorName,
        string? entityType,
        string? entityId,
        string? reason = null,
        object? before = null,
        object? after = null,
        Guid? approvalId = null,
        Guid? merchantId = null,
        string outcome = "success",
        string? ipAddress = null,
        string actorType = "staff");
}

public sealed class AdminAuditWriter(AdminDbContext db) : IAdminAuditWriter
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Record(
        string action,
        Guid? actorId,
        string? actorName,
        string? entityType,
        string? entityId,
        string? reason = null,
        object? before = null,
        object? after = null,
        Guid? approvalId = null,
        Guid? merchantId = null,
        string outcome = "success",
        string? ipAddress = null,
        string actorType = "staff")
    {
        var eventId = Guid.NewGuid();
        var occurred = DateTime.UtcNow;
        const string source = "admin";

        db.AuditLogs.Add(new AuditLog
        {
            EventId       = eventId,
            OccurredAtUtc = occurred,
            SourceModule  = source,
            ActorType     = actorType,
            ActorId       = actorId,
            ActorName     = actorName,
            Action        = action,
            EntityType    = entityType,
            EntityId      = entityId,
            MerchantId    = merchantId,
            Outcome       = outcome,
            ReasonText    = reason,
            Before        = Serialize(before),
            After         = Serialize(after),
            IpAddress     = ipAddress,
            ApprovalId    = approvalId,
            Hash          = AuditHash.Compute(eventId, occurred, source, actorId, action, entityId, outcome)
        });
    }

    private static string? Serialize(object? value) => value switch
    {
        null => null,
        string s => s,
        _ => JsonSerializer.Serialize(value, Json)
    };
}

/// <summary>Canonical SHA-256 used for every audit row Admin stores.</summary>
internal static class AuditHash
{
    public static string Compute(
        Guid EventId, DateTime OccurredAtUtc, string SourceModule,
        Guid? ActorId, string Action, string? EntityId, string Outcome)
    {
        // Property names and order must stay identical to the original ingest hash.
        var canonical = JsonSerializer.Serialize(new
        {
            EventId, OccurredAtUtc, SourceModule,
            ActorId, Action, EntityId, Outcome
        });
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
