using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models.Providers;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Providers.Services;

public class IntegrationHealthService(PaymentDbContext db) : IIntegrationHealthService
{
    public async Task<IReadOnlyList<IntegrationHealthDto>> ListProviderHealthAsync(CancellationToken ct = default)
    {
        var integrations = await db.ProviderIntegrations.AsNoTracking().ToListAsync(ct);
        var results = new List<IntegrationHealthDto>();
        foreach (var integration in integrations)
            results.Add(await ComputeAsync(integration.Id, integration.Status, ct));
        return results;
    }

    public async Task<IReadOnlyList<IntegrationHealthDto>> ListMerchantHealthAsync(CancellationToken ct = default)
    {
        var merchants = await db.MerchantIntegrations.AsNoTracking().ToListAsync(ct);
        return merchants.Select(m => new IntegrationHealthDto(m.Id, m.Status, null, 0, 0, 0, m.UpdatedAtUtc ?? m.CreatedAtUtc)).ToList();
    }

    public async Task<IntegrationHealthDto> RunCheckAsync(Guid integrationId, CancellationToken ct = default)
    {
        var integration = await db.ProviderIntegrations.FirstOrDefaultAsync(p => p.Id == integrationId, ct)
                          ?? throw new DomainException(StatusCodes.Status404NotFound, "provider.not_found", "Provider integration was not found.");
        var snapshot = await ComputeAsync(integration.Id, integration.Status, ct);
        db.ProviderHealthChecks.Add(new ProviderHealthCheck
        {
            ProviderIntegrationId = integration.Id,
            Status = snapshot.Status,
            ResponseTimeMs = snapshot.ResponseTimeMs,
            SuccessRate = snapshot.SuccessRate,
            FailureRate = snapshot.FailureRate,
            TimeoutRate = snapshot.TimeoutRate,
            LastCheckedAtUtc = snapshot.LastCheckedAtUtc
        });
        await db.SaveChangesAsync(ct);
        return snapshot;
    }

    private async Task<IntegrationHealthDto> ComputeAsync(Guid integrationId, IntegrationStatus fallback, CancellationToken ct)
    {
        var since = DateTime.UtcNow.AddHours(-24);
        var provider = await db.ProviderIntegrations.AsNoTracking().FirstAsync(p => p.Id == integrationId, ct);
        var attempts = await db.PaymentAttempts.AsNoTracking()
            .Where(a => a.ProviderCode == provider.ProviderCode && a.CreatedAtUtc >= since)
            .Select(a => a.Status)
            .ToListAsync(ct);
        var total = attempts.Count;
        var success = attempts.Count(s => s is "succeeded" or "captured" or "authorized");
        var timeout = attempts.Count(s => s is "timeout" or "unknown");
        var failure = Math.Max(0, total - success - timeout);
        decimal Rate(int part) => total == 0 ? 0 : Math.Round((decimal)part / total, 4);
        var last = await db.ProviderHealthChecks.AsNoTracking()
            .Where(h => h.ProviderIntegrationId == integrationId)
            .OrderByDescending(h => h.LastCheckedAtUtc)
            .FirstOrDefaultAsync(ct);
        return new IntegrationHealthDto(
            integrationId,
            fallback,
            last?.ResponseTimeMs,
            Rate(success),
            Rate(failure),
            Rate(timeout),
            DateTime.UtcNow);
    }
}
