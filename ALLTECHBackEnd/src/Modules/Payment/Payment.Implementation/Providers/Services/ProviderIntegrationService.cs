using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models.Providers;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Providers.Services;

public class ProviderIntegrationService(PaymentDbContext db) : IProviderIntegrationService
{
    public async Task<IReadOnlyList<ProviderIntegrationDto>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.ProviderIntegrations.AsNoTracking().OrderBy(p => p.DisplayName).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<ProviderIntegrationDto?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.ProviderIntegrations.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        return row is null ? null : Map(row);
    }

    public async Task<ProviderIntegrationDto> CreateAsync(CreateProviderIntegrationRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.ProviderCode) || string.IsNullOrWhiteSpace(request.DisplayName))
            throw new DomainException(StatusCodes.Status400BadRequest, "provider.invalid", "Provider code and display name are required.");

        var entity = new ProviderIntegration
        {
            ProviderCode = request.ProviderCode.Trim().ToUpperInvariant(),
            DisplayName = request.DisplayName.Trim(),
            ProviderType = request.ProviderType,
            BaseUrl = request.BaseUrl,
            Status = IntegrationStatus.Inactive,
            IsConfigured = false
        };
        db.ProviderIntegrations.Add(entity);
        await db.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.ProviderIntegrations.FirstOrDefaultAsync(p => p.Id == id, ct)
                     ?? throw new DomainException(StatusCodes.Status404NotFound, "provider.not_found", "Provider integration was not found.");
        entity.Status = IntegrationStatus.Inactive;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static ProviderIntegrationDto Map(ProviderIntegration p) =>
        new(p.Id, p.ProviderCode, p.DisplayName, p.ProviderType, p.Status, p.IsConfigured);
}
