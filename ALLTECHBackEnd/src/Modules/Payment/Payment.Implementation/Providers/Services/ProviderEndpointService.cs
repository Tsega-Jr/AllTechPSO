using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models.Providers;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Providers.Services;

public class ProviderEndpointService(PaymentDbContext db) : IProviderEndpointService
{
    public async Task<IReadOnlyList<ProviderEndpointDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default)
    {
        var rows = await db.ProviderEndpoints.AsNoTracking()
            .Where(e => e.ProviderIntegrationId == providerIntegrationId)
            .OrderBy(e => e.Name)
            .ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<ProviderEndpointDto> UpsertAsync(Guid providerIntegrationId, UpsertProviderEndpointRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Url))
            throw new DomainException(StatusCodes.Status400BadRequest, "endpoint.invalid", "Name and URL are required.");

        var existing = await db.ProviderEndpoints
            .FirstOrDefaultAsync(e => e.ProviderIntegrationId == providerIntegrationId && e.Name == request.Name && e.Purpose == request.Purpose, ct);

        if (existing is null)
        {
            existing = new ProviderEndpoint
            {
                ProviderIntegrationId = providerIntegrationId,
                Name = request.Name.Trim(),
                Url = request.Url.Trim(),
                HttpMethod = string.IsNullOrWhiteSpace(request.HttpMethod) ? "POST" : request.HttpMethod.Trim().ToUpperInvariant(),
                Purpose = request.Purpose,
                IsActive = true
            };
            db.ProviderEndpoints.Add(existing);
        }
        else
        {
            existing.Url = request.Url.Trim();
            existing.HttpMethod = string.IsNullOrWhiteSpace(request.HttpMethod) ? existing.HttpMethod : request.HttpMethod.Trim().ToUpperInvariant();
            existing.IsActive = true;
            existing.UpdatedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
        return Map(existing);
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.ProviderEndpoints.FirstOrDefaultAsync(e => e.Id == id, ct)
                     ?? throw new DomainException(StatusCodes.Status404NotFound, "endpoint.not_found", "Provider endpoint was not found.");
        entity.IsActive = false;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static ProviderEndpointDto Map(ProviderEndpoint e) =>
        new(e.Id, e.ProviderIntegrationId, e.Name, e.Url, e.HttpMethod, e.Purpose, e.IsActive);
}
