using AllTech.Shared.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using AllTech.Payments.Implementation.Admin;
using AllTech.Payments.Implementation.HttpClients;
using AllTech.Payments.Implementation.Interfaces;
using AllTech.Payments.Implementation.Providers.Interfaces;
using AllTech.Payments.Implementation.Providers.MockProvider;
using AllTech.Payments.Implementation.Providers.ProviderAdapters;
using AllTech.Payments.Implementation.Providers.Services;
using AllTech.Payments.Implementation.Providers.Telebirr;
using AllTech.Payments.Implementation.Services;
using AllTech.Payments.Implementation.Services.Encryption;
using AllTech.Payments.Implementation.Services.Admin;
using AllTech.Payments.Implementation.Services.Settlement;
using AllTech.Payments.Implementation.Services.Webhooks;

namespace AllTech.Payments.Implementation;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentImplementation(this IServiceCollection services)
    {
        // ── Encryption ───────────────────────────────────────────────
        services.AddSingleton<ICredentialEncryptionService, AesCredentialEncryptionService>();

        // ── Provider adapters ────────────────────────────────────────
        services.AddHttpClient<TelebirrAdapter>();
        services.AddHttpClient<CbeBirrAdapter>();
        services.AddHttpClient<MpesaAdapter>();
        services.AddHttpClient<AwashAdapter>();
        services.AddHttpClient<CybersourceAdapter>();

        services.AddScoped<IProviderAdapter, TelebirrAdapter>();
        services.AddScoped<IProviderAdapter, CbeBirrAdapter>();
        services.AddScoped<IProviderAdapter, MpesaAdapter>();
        services.AddScoped<IProviderAdapter, AwashAdapter>();
        services.AddScoped<IProviderAdapter, CybersourceAdapter>();

        // Developer mock provider (PAY-02-T08). Sandbox-only by design:
        // MockProviderAdapter hard-fails outside a sandbox environment.
        services.AddSingleton(resolver => resolver.GetRequiredService<IOptions<MockProviderOptions>>().Value);
        services.AddSingleton<IMockOutcomePolicy, MockOutcomePolicy>();
        services.AddScoped<IProviderAdapter, MockProviderAdapter>();

        // Telebirr (PAY-03-T01): options + RSA/SHA-256 signer for signed payloads.
        services.AddSingleton(resolver => resolver.GetRequiredService<IOptions<TelebirrOptions>>().Value);
        services.AddSingleton<TelebirrRsaSigner>();

        // ── Core services ────────────────────────────────────────────
        services.AddScoped<IPaymentIntentService, PaymentIntentService>();
        services.AddScoped<IMerchantCustomerQueryService, MerchantCustomerQueryService>();
        services.AddScoped<ICheckoutSessionService, CheckoutSessionService>();
        services.AddScoped<ITransactionEventService, TransactionEventService>();
        services.AddScoped<IReturnSignatureService, ReturnSignatureService>();
        services.AddScoped<IFeeCalculatorService, FeeCalculatorService>();
        services.AddScoped<ILedgerService, LedgerService>();
        services.AddScoped<IOutboxService, OutboxService>();
        services.AddScoped<IRefundService, RefundService>();
        services.AddScoped<IFinancialReportService, FinancialReportService>();
        services.AddScoped<ISettlementService, SettlementService>();
        services.AddScoped<SettlementBatchService>();
        services.AddScoped<IPayoutService, PayoutService>();
        services.AddScoped<IPaymentLinkService, PaymentLinkService>();
        services.AddScoped<IOwnerMetricsService, OwnerMetricsService>();
        services.AddScoped<IReconciliationService, ReconciliationService>();
        services.AddHttpClient<ISmsSender, SmsSender>();
        services.AddScoped<IEmailReceiptSender, EmailReceiptSender>();
        services.AddScoped<IPaymentNotificationService, PaymentNotificationService>();
        services.AddScoped<IRiskService, RiskService>();
        services.AddScoped<IPaymentStatusService, PaymentStatusService>();
        services.AddScoped<IRiskCaseService, RiskCaseService>();
        services.AddScoped<IAdminPaymentQueryService, AdminPaymentQueryService>();
        services.AddScoped<IAdminPaymentCommandService, AdminPaymentCommandService>();
        services.AddScoped<IAdminFinanceQueries, AdminFinanceQueries>();

        // ── Merchant Service Integration ─────────────────────────────
        services.AddMemoryCache();
        services.AddHttpClient<IMerchantApiClient, MerchantApiClient>((sp, client) =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            var baseUrl = config["Services:Merchant"] ?? "http://localhost:7092";
            client.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
            // The Merchant module's internal routes (e.g. registered webhook endpoints) need this key.
            var internalKey = ResolveInternalApiKey(config, sp.GetService<IHostEnvironment>());
            if (!string.IsNullOrWhiteSpace(internalKey))
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation("X-Internal-Key", internalKey);
            }
        });

        // ── Webhooks & Background ────────────────────────────────────
        // Merchant webhook URLs: connect only to public addresses (SSRF guard, no redirects).
        services.AddMerchantOutboundHttpClient("WebhookDispatcher");
        services.AddHttpClient<WebhookDeliveryService>();
        services.AddScoped<IWebhookDeliveryService, WebhookDeliveryService>();
        // Set AllTech_DISABLE_OUTBOX_PROCESSOR=true to stop outgoing webhook delivery, e.g. when
        // testing against a shared database. Messages stay pending until it is re-enabled.
        if (!string.Equals(Environment.GetEnvironmentVariable("AllTech_DISABLE_OUTBOX_PROCESSOR"), "true", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHostedService<BackgroundServices.PaymentOutboxProcessor>();
        }

        // Re-checks payments whose provider callback never arrived and expires unpaid ones.
        // Set AllTech_DISABLE_PENDING_RECOVERY=true to turn it off, e.g. against a shared database.
        if (!string.Equals(Environment.GetEnvironmentVariable("AllTech_DISABLE_PENDING_RECOVERY"), "true", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHostedService<BackgroundServices.PendingPaymentRecovery>();
        }

        // ── Provider infrastructure ──────────────────────────────────
        services.AddScoped<IProviderIntegrationService, ProviderIntegrationService>();
        services.AddScoped<IMerchantIntegrationService, MerchantIntegrationService>();
        services.AddScoped<IProviderCredentialService, ProviderCredentialService>();
        services.AddScoped<IProviderEndpointService, ProviderEndpointService>();
        services.AddScoped<IProviderCapabilityService, ProviderCapabilityService>();
        services.AddScoped<IIntegrationHealthService, IntegrationHealthService>();
        services.AddSingleton<Domain.IPaymentStateMachine, Domain.PaymentStateMachine>();

        return services;
    }

    /// <summary>Same key the internal routes check: Internal:ApiKey, then AllTech_INTERNAL_API_KEY, then the development default.</summary>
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
