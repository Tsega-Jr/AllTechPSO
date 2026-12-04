using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using AllTech.Merchants.Implementation.Developer.Interfaces;

namespace AllTech.Merchants.Implementation.Developer.Services;

public class ApiKeyRotationBackgroundService(
    IServiceScopeFactory scopeFactory,
    ILogger<ApiKeyRotationBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var apiKeyService = scope.ServiceProvider.GetRequiredService<IApiKeyService>();
                var expiredCount = await apiKeyService.ProcessAutomaticKeyRotationAsync(stoppingToken);
                if (expiredCount > 0)
                {
                    logger.LogInformation("Reconciled {Count} expired API keys following rotation grace period.", expiredCount);
                }
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error occurred during automatic API key rotation reconciliation");
            }

            await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
        }
    }
}
