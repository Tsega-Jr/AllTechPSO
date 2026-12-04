using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Enums.Providers;
using AllTech.Payments.Infrastructure.Models.Providers;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Providers.Services;

public class MerchantIntegrationService(PaymentDbContext db) : IMerchantIntegrationService
{
    public async Task<IReadOnlyList<MerchantIntegrationDto>> ListAsync(Guid? merchantId, CancellationToken ct = default)
    {
        var query = db.MerchantIntegrations.AsNoTracking().AsQueryable();
        if (merchantId is Guid mid)
            query = query.Where(m => m.MerchantId == mid);
        var rows = await query.OrderBy(m => m.Name).ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task<MerchantIntegrationDto?> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.MerchantIntegrations.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id, ct);
        return row is null ? null : Map(row);
    }

    public async Task<MerchantIntegrationDto> CreateAsync(CreateMerchantIntegrationRequest request, CancellationToken ct = default)
    {
        if (request.MerchantId == Guid.Empty || string.IsNullOrWhiteSpace(request.Name))
            throw new DomainException(StatusCodes.Status400BadRequest, "merchant_integration.invalid", "Merchant id and name are required.");

        var entity = new MerchantIntegration
        {
            MerchantId = request.MerchantId,
            Name = request.Name.Trim(),
            Environment = request.Environment,
            PaymentMethods = request.PaymentMethods,
            Status = IntegrationStatus.Inactive
        };
        db.MerchantIntegrations.Add(entity);
        await db.SaveChangesAsync(ct);
        return Map(entity);
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.MerchantIntegrations.FirstOrDefaultAsync(m => m.Id == id, ct)
                     ?? throw new DomainException(StatusCodes.Status404NotFound, "merchant_integration.not_found", "Merchant integration was not found.");
        entity.Status = IntegrationStatus.Inactive;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static MerchantIntegrationDto Map(MerchantIntegration m) =>
        new(m.Id, m.MerchantId, m.Name, m.Environment, m.Status, m.PaymentMethods);
}
