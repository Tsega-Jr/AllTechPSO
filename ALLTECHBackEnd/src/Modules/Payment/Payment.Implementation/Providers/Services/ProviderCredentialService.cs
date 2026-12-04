using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation.Providers.DTOs;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Implementation.Services.Encryption;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Payments.Infrastructure.Models.Providers;
using AllTech.Shared.Exceptions;

namespace AllTech.Payments.Implementation.Providers.Services;

public class ProviderCredentialService(
    PaymentDbContext db,
    ICredentialEncryptionService encryption) : IProviderCredentialService
{
    public async Task<IReadOnlyList<ProviderCredentialDto>> ListAsync(Guid providerIntegrationId, CancellationToken ct = default)
    {
        var rows = await db.ProviderCredentials.AsNoTracking()
            .Where(c => c.ProviderIntegrationId == providerIntegrationId)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);
        return rows.Select(Map).ToList();
    }

    public async Task CreateAsync(CreateProviderCredentialRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Name) || string.IsNullOrWhiteSpace(request.Secret))
            throw new DomainException(StatusCodes.Status400BadRequest, "credential.invalid", "Name and secret are required.");

        var exists = await db.ProviderIntegrations.AnyAsync(p => p.Id == request.ProviderIntegrationId, ct);
        if (!exists)
            throw new DomainException(StatusCodes.Status404NotFound, "provider.not_found", "Provider integration was not found.");

        db.ProviderCredentials.Add(new ProviderCredential
        {
            ProviderIntegrationId = request.ProviderIntegrationId,
            CredentialType = request.CredentialType,
            Name = request.Name.Trim(),
            SecretRef = encryption.Encrypt(request.Secret),
            IsActive = true,
            LastRotatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task RotateAsync(Guid id, RotateProviderCredentialRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.NewSecret))
            throw new DomainException(StatusCodes.Status400BadRequest, "credential.invalid", "New secret is required.");
        var entity = await db.ProviderCredentials.FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw new DomainException(StatusCodes.Status404NotFound, "credential.not_found", "Provider credential was not found.");
        entity.SecretRef = encryption.Encrypt(request.NewSecret);
        entity.LastRotatedAtUtc = DateTime.UtcNow;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task DeactivateAsync(Guid id, CancellationToken ct = default)
    {
        var entity = await db.ProviderCredentials.FirstOrDefaultAsync(c => c.Id == id, ct)
                     ?? throw new DomainException(StatusCodes.Status404NotFound, "credential.not_found", "Provider credential was not found.");
        entity.IsActive = false;
        entity.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    private static ProviderCredentialDto Map(ProviderCredential c) =>
        new(c.Id, c.ProviderIntegrationId, c.CredentialType, c.Name, c.IsActive, c.ExpiresAtUtc, c.LastRotatedAtUtc);
}
