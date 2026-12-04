using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Infrastructure.DataContexts;

namespace AllTech.Admin.Implementation.Approvals.Services;

public class ApprovalExpiryService(
    IServiceScopeFactory scopeFactory,
    ILogger<ApprovalExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
                var appliers = scope.ServiceProvider.GetServices<IApprovalEffectApplier>().ToArray();

                var expired = await db.ApprovalRequests
                    .Where(a => a.Status == "pending" && a.ExpiresAtUtc < DateTime.UtcNow)
                    .ToListAsync(stoppingToken);

                foreach (var a in expired)
                {
                    a.Status = "expired";

                    // Release entities a local applier parked in pending_approval.
                    if (!ApprovalRouting.IsFrozen(a.ActionType))
                    {
                        var applier = appliers.FirstOrDefault(x => x.Handles(a.ActionType));
                        if (applier is not null)
                            await applier.RevertAsync(a, "expired", stoppingToken);
                    }
                }

                if (expired.Count > 0)
                {
                    await db.SaveChangesAsync(stoppingToken);
                    logger.LogInformation("Expired {Count} approval requests", expired.Count);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Approval expiry job error");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }
}
