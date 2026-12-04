using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Infrastructure.DataContexts;

namespace AllTech.Payments.Implementation.BackgroundServices;

/// <summary>
/// Provider callbacks can be late or lost. Without this job a payment whose callback never arrives
/// stays "pending" until someone happens to check its status, and an unpaid payment only expires
/// when the customer retries checkout. Every <see cref="Interval"/>:
/// <list type="number">
/// <item>Open payments with a provider attempt are re-checked through <see cref="IPaymentStatusService"/>
/// (at most every <see cref="RecheckEvery"/> each). That service queries only providers with a real
/// status query (stubs are skipped) and confirms the payment when the provider says paid.</item>
/// <item>Open payments past their deadline by more than <see cref="ExpiryGrace"/> get one last check,
/// then are expired with <see cref="IPaymentIntentService.ExpireIfUnpaidAsync"/>.</item>
/// </list>
/// Set AllTech_DISABLE_PENDING_RECOVERY=true to turn it off (e.g. against a shared database).
/// </summary>
public sealed class PendingPaymentRecovery(IServiceScopeFactory scopes, ILogger<PendingPaymentRecovery> logger) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);
    public static readonly TimeSpan RecheckEvery = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan FirstCheckAfter = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan ExpiryGrace = TimeSpan.FromMinutes(5);
    private const int BatchSize = 50;

    private readonly ConcurrentDictionary<Guid, DateTime> _lastChecked = new();

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        try
        {
            do
            {
                try
                {
                    await RunOnceAsync(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Pending payment recovery pass failed");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>One pass. Returns how many payments were re-checked and how many expired.</summary>
    public async Task<(int Checked, int Expired)> RunOnceAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var open = PaymentIntentService.OpenStatuses;
        List<(Guid Id, Guid MerchantId)> toCheck;
        List<(Guid Id, Guid MerchantId)> toExpire;

        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
            var startedBefore = nowUtc - FirstCheckAfter;

            toCheck = (await db.PaymentIntents.AsNoTracking()
                    .Where(i => open.Contains(i.Status) &&
                                i.Attempts.Any(a => a.ProviderReference != null && a.ProviderCode != null && a.StartedAt <= startedBefore))
                    .OrderBy(i => i.CreatedAtUtc)
                    .Select(i => new { i.Id, i.MerchantId })
                    .Take(BatchSize * 4)
                    .ToListAsync(ct))
                .Where(i => !_lastChecked.TryGetValue(i.Id, out var last) || nowUtc - last >= RecheckEvery)
                .Take(BatchSize)
                .Select(i => (i.Id, i.MerchantId))
                .ToList();

            var expiredBefore = nowUtc - ExpiryGrace;
            toExpire = (await db.PaymentIntents.AsNoTracking()
                    .Where(i => open.Contains(i.Status) && i.ExpiresAt != null && i.ExpiresAt <= expiredBefore)
                    .OrderBy(i => i.ExpiresAt)
                    .Select(i => new { i.Id, i.MerchantId })
                    .Take(BatchSize)
                    .ToListAsync(ct))
                .Select(i => (i.Id, i.MerchantId))
                .ToList();
        }

        var checkedCount = 0;
        // A payment about to expire gets a final check first: the customer may have paid.
        foreach (var (id, merchantId) in toCheck.Concat(toExpire).DistinctBy(i => i.Item1))
        {
            ct.ThrowIfCancellationRequested();
            if (await CheckAsync(id, merchantId, ct))
            {
                checkedCount++;
            }
            _lastChecked[id] = nowUtc;
        }

        var expiredCount = 0;
        foreach (var (id, _) in toExpire)
        {
            ct.ThrowIfCancellationRequested();
            using var scope = scopes.CreateScope();
            var intents = scope.ServiceProvider.GetRequiredService<IPaymentIntentService>();
            try
            {
                if (await intents.ExpireIfUnpaidAsync(id, ct))
                {
                    expiredCount++;
                    logger.LogInformation("Payment intent {IntentId} expired unpaid", id);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Could not expire payment intent {IntentId}", id);
            }
        }

        // Forget payments that are no longer open so the map can't grow without bound.
        foreach (var stale in _lastChecked.Where(kv => nowUtc - kv.Value > TimeSpan.FromHours(6)).Select(kv => kv.Key).ToList())
        {
            _lastChecked.TryRemove(stale, out _);
        }

        return (checkedCount, expiredCount);
    }

    private async Task<bool> CheckAsync(Guid intentId, Guid merchantId, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var status = scope.ServiceProvider.GetRequiredService<IPaymentStatusService>();
        try
        {
            await status.InquireStatusAsync(intentId.ToString(), merchantId, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Status re-check failed for payment intent {IntentId}", intentId);
            return false;
        }
    }
}
