using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;

namespace AllTech.Admin.Implementation.Approvals.Services;

public class OutboxDispatcherService(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClientFactory,
    ILogger<OutboxDispatcherService> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly int[] BackoffSeconds = [10, 30, 60, 120, 300];

    /// <summary>
    /// 4xx responses that mean "we could not get through" (bad service key, throttling,
    /// timeouts) rather than "the owner refused the action". These are retried.
    /// </summary>
    private static readonly HashSet<HttpStatusCode> RetryableClientErrors =
    [
        HttpStatusCode.Unauthorized,
        HttpStatusCode.Forbidden,
        HttpStatusCode.RequestTimeout,
        HttpStatusCode.TooManyRequests
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try { await ProcessBatchAsync(stoppingToken); }
            catch (Exception ex) { logger.LogError(ex, "Outbox dispatcher error"); }
            await Task.Delay(Interval, stoppingToken);
        }
    }

    public async Task ProcessBatchAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();

        var due = await db.AdminOutbox
            .Where(o => o.Status == "pending" && o.NextAttemptAtUtc <= DateTime.UtcNow)
            .OrderBy(o => o.NextAttemptAtUtc)
            .Take(20)
            .ToListAsync(ct);

        foreach (var row in due)
            await DispatchAsync(db, row, ct);
    }

    private async Task DispatchAsync(AdminDbContext db, AdminOutbox row, CancellationToken ct)
    {
        row.Status   = "processing";
        row.Attempts++;
        await db.SaveChangesAsync(ct);

        var approval = await db.ApprovalRequests.FirstOrDefaultAsync(a => a.Id == row.ApprovalId, ct);

        try
        {
            var isPayment = string.Equals(row.TargetModule, "payment", StringComparison.OrdinalIgnoreCase);
            var payload = isPayment
                ? OwnerPayload.WithIdempotency(row.PayloadJson, row.IdempotencyKey, row.ApprovalId)
                : row.PayloadJson;

            var client  = httpClientFactory.CreateClient($"owner-{row.TargetModule.ToLowerInvariant()}");
            using var request = new HttpRequestMessage(HttpMethod.Post, row.Endpoint)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            };
            request.Headers.Add("Idempotency-Key", row.IdempotencyKey);
            request.Headers.Add("X-Approval-Id", row.ApprovalId.ToString());

            var actor = await ResolveActorAsync(db, row.ApprovalId, approval, ct);
            if (actor is not null)
                request.Headers.Add("X-Actor", actor);

            using var response = await client.SendAsync(request, ct);

            if (response.IsSuccessStatusCode)
            {
                row.Status         = "delivered";
                row.ProcessedAtUtc = DateTime.UtcNow;
                row.LastError      = null;

                if (approval is not null)
                {
                    approval.ExecutionState = "applied";
                    approval.LastError      = null;
                    approval.OwnerVersion   = await ReadOwnerVersionAsync(response, ct) ?? approval.OwnerVersion;
                }
            }
            else if ((int)response.StatusCode is >= 400 and < 500 && !RetryableClientErrors.Contains(response.StatusCode))
            {
                // Business rejection — do not retry
                var error = await response.Content.ReadAsStringAsync(ct);
                row.Status    = "dead";
                row.LastError = $"{(int)response.StatusCode}: {error[..Math.Min(500, error.Length)]}";

                if (approval is not null)
                {
                    approval.ExecutionState = "rejected_by_owner";
                    approval.LastError      = row.LastError;
                }
            }
            else
            {
                var error = await response.Content.ReadAsStringAsync(ct);
                ScheduleRetry(row, $"HTTP {(int)response.StatusCode}: {error}");
            }
        }
        catch (Exception ex)
        {
            ScheduleRetry(row, ex.Message);
        }

        // Retries exhausted: surface the approval as failed so staff can inspect and retry it.
        if (row.Status == "dead" && approval is not null && approval.ExecutionState == "applying")
        {
            approval.ExecutionState = "failed";
            approval.LastError      = row.LastError;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>The staff member whose approval released the action; falls back to the requester.</summary>
    private static async Task<string?> ResolveActorAsync(AdminDbContext db, Guid approvalId, ApprovalRequest? approval, CancellationToken ct)
    {
        var approver = await db.ApprovalDecisions.AsNoTracking()
            .Where(d => d.ApprovalId == approvalId && d.Decision == "approved")
            .OrderByDescending(d => d.DecidedAtUtc)
            .Select(d => (Guid?)d.DecidedBy)
            .FirstOrDefaultAsync(ct);

        var id = approver ?? approval?.RequestedBy;
        return id is { } g && g != Guid.Empty ? g.ToString() : null;
    }

    private static async Task<string?> ReadOwnerVersionAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: ct);
            if (body.ValueKind != JsonValueKind.Object) return null;
            if (body.TryGetProperty("ownerVersion", out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString();
            if (body.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object &&
                data.TryGetProperty("ownerVersion", out var dv) && dv.ValueKind == JsonValueKind.String)
                return dv.GetString();
        }
        catch (JsonException) { }
        catch (NotSupportedException) { }
        return null;
    }

    private static void ScheduleRetry(AdminOutbox row, string error)
    {
        row.LastError = error[..Math.Min(500, error.Length)];
        var idx = Math.Min(row.Attempts - 1, BackoffSeconds.Length - 1);
        row.NextAttemptAtUtc = DateTime.UtcNow.AddSeconds(BackoffSeconds[idx]);

        if (row.Attempts >= 10)
            row.Status = "dead";
        else
            row.Status = "pending";
    }
}
