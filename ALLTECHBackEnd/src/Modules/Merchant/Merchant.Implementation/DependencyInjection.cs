using Microsoft.Extensions.Hosting;
using AllTech.Shared.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Merchants.Implementation.Developer.Interfaces;
using AllTech.Merchants.Implementation.Developer.Services;
using AllTech.Merchants.Implementation.HttpClients;
using AllTech.Merchants.Implementation.Interfaces;
using AllTech.Merchants.Implementation.Services;

namespace AllTech.Merchants.Implementation;

public static class DependencyInjection
{
    public static IServiceCollection AddMerchantImplementation(this IServiceCollection services)
    {
        // Calls to merchant-supplied URLs (webhook test sends, callback pings): SSRF-guarded.
        services.AddMerchantOutboundHttpClient();

        services.AddHttpClient<IIdentityApiClient, IdentityApiClient>((sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var baseUrl = config["Services:Identity"] ?? "http://localhost:7091";
            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddTransient<PaymentEnvironmentHandler>();
        services.AddHttpClient<IPaymentApiClient, PaymentApiClient>((sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var baseUrl = config["Services:Payment"] ?? "http://localhost:7094";
            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(15);
            // The Payment API serves merchant data only to trusted callers: this module proves it is one
            // with the service-to-service key (it has already checked the merchant user's access).
            var internalKey = ResolveInternalApiKey(config, sp.GetService<IHostEnvironment>());
            if (!string.IsNullOrWhiteSpace(internalKey))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-Internal-Key", internalKey);
            }
        }).AddHttpMessageHandler<PaymentEnvironmentHandler>();

        services.AddHttpClient<IAdminApiClient, AdminApiClient>((sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var baseUrl = config["Services:Admin"] ?? "http://localhost:7093";
            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(15);
        });

        services.AddHttpClient<IBotProtectionService, BotProtectionService>((sp, client) =>
        {
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        services.AddMemoryCache();
        services.AddScoped<IMerchantService, MerchantService>();
        services.AddSingleton<MerchantRegistrationEventHub>();
        services.AddScoped<IMerchantUserService, MerchantUserService>();
        services.AddScoped<IMerchantDocumentService, MerchantDocumentService>();
        services.AddScoped<ISettlementAccountService, SettlementAccountService>();
        services.AddScoped<IMerchantAdminService, MerchantAdminService>();
        services.AddScoped<IMerchantDashboardService, MerchantDashboardService>();
        services.AddScoped<IRefundPolicyService, RefundPolicyService>();

        services.AddScoped<IDeveloperService, DeveloperService>();
        services.AddScoped<IApplicationService, ApplicationService>();
        services.AddScoped<IApiKeyService, ApiKeyService>();
        services.AddScoped<ApiKeyVerifier>();
        services.AddScoped<IScopeService, ScopeService>();
        services.AddScoped<ISandboxService, SandboxService>();
        // Merchant webhook secrets and API secret keys are encrypted with a configured key (required in
        // Production); rows written under the old built-in keys are re-encrypted once at startup.
        services.AddSingleton(sp => new MerchantSecretMasterKey(MerchantSecretCipher.ResolveMasterKey(
            sp.GetRequiredService<IConfiguration>(),
            sp.GetRequiredService<Microsoft.Extensions.Hosting.IHostEnvironment>(),
            sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<MerchantSecretCipher>>())));
        services.AddSingleton(sp => new WebhookSecretCipher(sp.GetRequiredService<MerchantSecretMasterKey>().Key));
        services.AddSingleton(sp => new ApiKeySecretCipher(sp.GetRequiredService<MerchantSecretMasterKey>().Key));
        services.AddHostedService<MerchantSecretReencryption>();
        services.AddScoped<IWebhookService, WebhookService>();
        services.AddScoped<IApiLogService, ApiLogService>();
        services.AddScoped<IApiUsageService, ApiUsageService>();
        services.AddScoped<IDeveloperDashboardService, DeveloperDashboardService>();

        services.AddHostedService<ApiKeyRotationBackgroundService>();

        return services;
    }

    /// <summary>Internal:ApiKey, then AllTech_INTERNAL_API_KEY, then the development default (same as every module).</summary>
    private static string? ResolveInternalApiKey(IConfiguration configuration, IHostEnvironment? environment)
    {
        var key = configuration["Internal:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            key = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
        if (!string.IsNullOrWhiteSpace(key))
            return key.Trim();
        return environment?.IsDevelopment() == true ? "AllTech-dev-internal-key" : null;
    }

}