using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AllTech.Payments.Implementation.Services.Settlement;

/// <summary>
/// Hosted background service that runs the nightly settlement batch.
///
/// Default schedule: 02:00 UTC daily.
/// Uses IServiceScopeFactory so that multiple replicas can run safely
/// (each gets its own DbContext and transaction scope).
///
/// Owner: Rehimet Ahimed (Tk 2–13)
///
/// TODO: Switch to Quartz.NET or Hangfire for distributed cron scheduling
///       when multi-replica HA deployment is required.
/// </summary>
public class NightlySettlementJob : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<NightlySettlementJob> _logger;

    /// <summary>Hour (UTC) at which the settlement run triggers.</summary>
    private const int SettlementHourUtc = 2;

    public NightlySettlementJob(
        IServiceScopeFactory scopeFactory,
        ILogger<NightlySettlementJob> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("NightlySettlementJob started. Will run daily at {Hour}:00 UTC.", SettlementHourUtc);

        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            var nextRun = CalculateNextRun(now);
            var delay = nextRun - now;

            _logger.LogInformation(
                "Next settlement run scheduled at {NextRun} (in {Delay})",
                nextRun, delay);

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            await RunSettlementSafe(stoppingToken);
        }

        _logger.LogInformation("NightlySettlementJob shutting down.");
    }

    private async Task RunSettlementSafe(CancellationToken ct)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<SettlementBatchService>();

            // Settle the previous full day (00:00 to 00:00 UTC)
            var today = DateTime.UtcNow.Date;
            var periodStart = today.AddDays(-1);
            var periodEnd = today;

            _logger.LogInformation(
                "Running nightly settlement for {Start} to {End}",
                periodStart, periodEnd);

            var batches = await service.RunSettlementAsync(periodStart, periodEnd, ct);

            _logger.LogInformation(
                "Nightly settlement completed: {BatchCount} batches created.", batches.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Nightly settlement job failed. Will retry next cycle.");
        }
    }

    /// <summary>
    /// Calculates the next run time. If we've already passed the target hour today,
    /// schedule for the same hour tomorrow.
    /// </summary>
    private static DateTime CalculateNextRun(DateTime now)
    {
        var todayTarget = now.Date.AddHours(SettlementHourUtc);
        return now < todayTarget ? todayTarget : todayTarget.AddDays(1);
    }
}
