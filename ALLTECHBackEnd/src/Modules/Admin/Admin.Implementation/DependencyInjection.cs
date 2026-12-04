using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Admin.Implementation.Approvals.Interfaces;
using AllTech.Admin.Implementation.Approvals.Services;
using AllTech.Admin.Implementation.Fees.Services;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Admin.Implementation.Interfaces;
using AllTech.Admin.Implementation.OwnerMetrics;
using AllTech.Admin.Implementation.Risk;
using AllTech.Admin.Implementation.Services;

namespace AllTech.Admin.Implementation;

public static class DependencyInjection
{
    public static IServiceCollection AddAdminImplementation(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMemoryCache();
        services.AddScoped<ISystemConfigService, SystemConfigService>();
        services.AddScoped<IFeatureFlagService, FeatureFlagService>();
        services.AddScoped<IConfigurationVersionService, ConfigurationVersionService>();
        services.AddScoped<IOperationalAlertService, OperationalAlertService>();
        services.AddScoped<IDashboardService, DashboardService>();
        services.AddScoped<IDocumentTypeService, DocumentTypeService>();
        services.AddScoped<IMerchantConfigurationService, MerchantConfigurationService>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IMaintenanceWindowService, MaintenanceWindowService>();

        // Dashboard metrics always come from the owning modules; missing owner APIs render as "unavailable".
        services.AddScoped<IOwnerMetricsService, LiveOwnerMetricsService>();

        services.AddScoped<IAdminAuditWriter, AdminAuditWriter>();

        // Approval engine
        services.AddScoped<IApprovalService, ApprovalService>();
        services.AddScoped<IApprovalPolicyService, ApprovalPolicyService>();
        services.AddScoped<IApproverCapacityService, ApproverCapacityService>();
        services.AddScoped<IApprovalOperationsService, ApprovalOperationsService>();
        services.AddScoped<IApprovalEffectApplier, ApprovalPolicyChangeApplier>();
        services.AddHostedService<ApprovalExpiryService>();
        services.AddHostedService<OutboxDispatcherService>();

        // Risk rules stay in Payment; Admin raises approvals for them once Payment's commands exist.
        services.AddSingleton(new RiskRuleOptions
        {
            PaymentCommandsEnabled = bool.TryParse(configuration[$"{RiskRuleOptions.SectionName}:PaymentCommandsEnabled"], out var riskOn) && riskOn
        });

        // Fee management (Admin DB is the system of record; assignments are read from Merchant)
        services.AddScoped<IFeePlanService, FeePlanService>();
        services.AddScoped<IMerchantFeeOverrideService, MerchantFeeOverrideService>();
        services.AddScoped<IProviderFeeService, ProviderFeeService>();
        services.AddScoped<IMerchantFeeAssignmentReader, MerchantFeeAssignmentReader>();
        services.AddScoped<IFeeDashboardService, FeeDashboardService>();
        services.AddScoped<IApprovalEffectApplier, FeeApprovalApplier>();
        services.AddHostedService<FeeScheduleActivationService>();

        var paymentUrl = configuration["Services:Payment"] ?? configuration["Modules:PaymentBaseUrl"] ?? "http://localhost:7094";
        var merchantUrl = configuration["Services:Merchant"] ?? configuration["Modules:MerchantBaseUrl"] ?? "http://localhost:7092";
        var identityUrl = configuration["Services:Identity"] ?? configuration["Modules:IdentityBaseUrl"] ?? "http://localhost:7091";

        // Live permission checks for write requests. The caller's own bearer token is the
        // credential, so no internal key is attached.
        services.AddHttpClient<IIdentityAccessClient, IdentityAccessClient>(client =>
        {
            client.BaseAddress = new Uri(identityUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(3);
        });

        // Payment's /internal/v1 endpoints require the shared service key.
        services.AddTransient<InternalKeyHandler>();

        services.AddHttpClient<IPaymentOwnerClient, PaymentOwnerClient>((sp, client) =>
        {
            AddInternalKey(sp, client);
            client.BaseAddress = new Uri(paymentUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(2);
        });
        services.AddHttpClient<IMerchantOwnerClient, MerchantOwnerClient>((sp, client) =>
        {
            AddInternalKey(sp, client);
            client.BaseAddress = new Uri(merchantUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(2);
        });
        services.AddHttpClient<IMerchantApiClient, MerchantApiClient>((sp, client) =>
        {
            AddInternalKey(sp, client);
            client.BaseAddress = new Uri(merchantUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });

        // Named clients for outbox dispatcher
        services.AddHttpClient("owner-merchant", (sp, client) =>
        {
            AddInternalKey(sp, client);
            client.BaseAddress = new Uri(merchantUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient("owner-payment", (sp, client) =>
        {
            AddInternalKey(sp, client);
            client.BaseAddress = new Uri(paymentUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        }).AddHttpMessageHandler<InternalKeyHandler>();

        return services;
    }

    /// <summary>
    /// Payment and Merchant only serve their internal routes (approval commands, metrics, merchant
    /// data) to callers with the service-to-service key: Internal:ApiKey, then AllTech_INTERNAL_API_KEY,
    /// then the development default.
    /// </summary>
    private static void AddInternalKey(IServiceProvider sp, HttpClient client)
    {
        var configuration = sp.GetRequiredService<IConfiguration>();
        var key = configuration["Internal:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            key = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
        if (string.IsNullOrWhiteSpace(key) && sp.GetService<IHostEnvironment>()?.IsDevelopment() == true)
            key = "AllTech-dev-internal-key";
        if (!string.IsNullOrWhiteSpace(key))
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-Internal-Key", key.Trim());
    }

}
