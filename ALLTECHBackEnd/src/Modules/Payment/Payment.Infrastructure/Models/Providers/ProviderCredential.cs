using AllTech.Payments.Infrastructure.Enums.Providers;

using AllTech.Shared.Models;
namespace AllTech.Payments.Infrastructure.Models.Providers;

public class ProviderCredential : BaseEntity
{
    public Guid ProviderIntegrationId { get; set; }
    public CredentialType CredentialType { get; set; }
    public string Name { get; set; } = string.Empty;
    public string SecretRef { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime? ExpiresAtUtc { get; set; }
    public DateTime? LastRotatedAtUtc { get; set; }
    public string? LastRotatedBy { get; set; }
}