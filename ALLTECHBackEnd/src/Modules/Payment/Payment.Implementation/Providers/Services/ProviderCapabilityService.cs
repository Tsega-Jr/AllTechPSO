using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models.Providers;

namespace AllTech.Payments.Implementation.Providers.Services;

public class ProviderCapabilityService(PaymentDbContext db) : IProviderCapabilityService
{
    public async Task<IReadOnlyList<ProviderCapabilityDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default)
    {
        var rows = await db.ProviderCapabilities.AsNoTracking()
            .Where(c => c.ProviderIntegrationId == providerIntegrationId)
            .ToListAsync(ct);
        return rows.Select(c => new ProviderCapabilityDto(c.Id, c.ProviderIntegrationId, c.Capability, c.IsEnabled)).ToList();
    }

    public async Task SetAsync(Guid providerIntegrationId, SetProviderCapabilityRequest request, CancellationToken ct = default)
    {
        var existing = await db.ProviderCapabilities
            .FirstOrDefaultAsync(c => c.ProviderIntegrationId == providerIntegrationId && c.Capability == request.Capability, ct);
        if (existing is null)
        {
            db.ProviderCapabilities.Add(new ProviderCapability
            {
                ProviderIntegrationId = providerIntegrationId,
                Capability = request.Capability,
                IsEnabled = request.IsEnabled
            });
        }
        else
        {
            existing.IsEnabled = request.IsEnabled;
            existing.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }
}
