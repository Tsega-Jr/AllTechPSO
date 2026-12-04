using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Admin.Implementation.Services;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Implementation.Fees.Services;

/// <summary>
/// Every 5 minutes: activates approved fee versions and provider schedules whose effective
/// date has arrived, and expires merchant overrides past their expiry.
/// </summary>
public class FeeScheduleActivationService(
    IServiceScopeFactory scopeFactory,
    ILogger<FeeScheduleActivationService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            using (var scope = scopeFactory.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
                var audit = scope.ServiceProvider.GetRequiredService<IAdminAuditWriter>();
                try
                {
                    await RunOnceAsync(db, audit, DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Fee schedule activation job failed");
                    await RaiseAlertAsync(db, ex, stoppingToken);
                }
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    public static async Task<int> RunOnceAsync(AdminDbContext db, IAdminAuditWriter audit, DateTime now, CancellationToken ct)
    {
        var changed = 0;

        var versions = await db.FeePlanVersions.Include(v => v.FeePlan)
            .Where(v => v.Status == FeeStatuses.Scheduled && v.EffectiveFromUtc <= now)
            .ToListAsync(ct);
        foreach (var v in versions)
        {
            v.Status = FeeStatuses.Active;
            v.UpdatedAtUtc = now;
            v.RowVersion++;
            if (v.FeePlan.Status == FeeStatuses.Draft) v.FeePlan.Status = FeeStatuses.Active;
            audit.Record("fee.version.activate", null, null, "FeePlanVersion", v.Id.ToString(),
                "Scheduled activation", approvalId: v.ApprovalRequestId, actorType: "system");
            changed++;
        }

        var schedules = await db.ProviderFeeSchedules
            .Where(s => s.Status == FeeStatuses.Scheduled && s.EffectiveFromUtc <= now)
            .ToListAsync(ct);
        foreach (var s in schedules)
        {
            await FeeApprovalApplier.ActivateProviderScheduleAsync(db, s, now, ct);
            s.UpdatedAtUtc = now;
            s.RowVersion++;
            audit.Record("provider_fee.schedule.activate", null, null, "ProviderFeeSchedule", s.Id.ToString(),
                "Scheduled activation", approvalId: s.ApprovalRequestId, actorType: "system");
            changed++;
        }

        var expired = await db.MerchantFeeOverrides
            .Where(o => o.Status == FeeStatuses.Active && o.ExpiresAtUtc != null && o.ExpiresAtUtc <= now)
            .ToListAsync(ct);
        foreach (var o in expired)
        {
            o.Status = FeeStatuses.Expired;
            o.UpdatedAtUtc = now;
            audit.Record("fee.override.expire", null, null, "MerchantFeeOverride", o.Id.ToString(),
                merchantId: o.MerchantId, actorType: "system");
            changed++;
        }

        if (changed > 0) await db.SaveChangesAsync(ct);
        return changed;
    }

    private async Task RaiseAlertAsync(AdminDbContext db, Exception ex, CancellationToken ct)
    {
        try
        {
            db.ChangeTracker.Clear();
            db.OperationalAlerts.Add(new OperationalAlert
            {
                AlertType = "fee.activation_failed",
                Severity  = "warning",
                Source    = "admin.fees",
                Message   = "Scheduled fee activation failed. Scheduled versions or expiring overrides may be late.",
                Payload   = JsonSerializer.Serialize(new { error = ex.Message })
            });
            await db.SaveChangesAsync(ct);
        }
        catch (Exception alertEx)
        {
            logger.LogError(alertEx, "Could not record the fee activation alert");
        }
    }
}
