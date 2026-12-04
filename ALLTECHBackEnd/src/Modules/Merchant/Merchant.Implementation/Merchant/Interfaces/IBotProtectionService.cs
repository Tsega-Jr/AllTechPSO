namespace AllTech.Merchants.Implementation.Interfaces;

public record BotProtectionConfigDto(
    bool Enabled,
    string Provider,
    string SiteKey);

public interface IBotProtectionService
{
    BotProtectionConfigDto GetConfig();
    Task ValidateTokenAsync(string? token, string? remoteIp, CancellationToken ct = default);
}
