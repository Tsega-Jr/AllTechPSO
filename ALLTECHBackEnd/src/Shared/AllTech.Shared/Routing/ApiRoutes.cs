namespace AllTech.Shared.Routing;

public static class ApiRoutes
{
    public const string Root = "api/v1";

    public const string Ping = Root + "/ping";
    public const string Auth = Root + "/auth";
    public const string Users = Root + "/users";
    public const string Roles = Root + "/roles";
    public const string Permissions = Root + "/permissions";
    public const string Merchants = Root + "/merchants";
    public const string Payments = Root + "/payments";
    public const string Transactions = Root + "/transactions";
    public const string Providers = Root + "/providers";
    public const string Risk = Root + "/risk";
    public const string Disputes = Root + "/disputes";
    public const string Fees = Root + "/fees";
    public const string Settlements = Root + "/settlements";
    public const string Reconciliation = Root + "/reconciliation";
    public const string Reports = Root + "/reports";
    public const string Refunds = Root + "/refunds";
    public const string InternalMetrics = "internal/v1/metrics";
    public const string InternalFraudCounts = "internal/v1/fraud/counts";
    public const string Webhooks = Root + "/webhooks";
    public const string Health = "/health";

    public const string Developers = Root + "/developers";
    public const string Applications = Root + "/applications";
    public const string ApiKeys = Root + "/api-keys";
    public const string Scopes = Root + "/scopes";
    public const string Sandbox = Root + "/sandbox";
    public const string ApiUsage = Root + "/api-usage";
    public const string ApiLogs = Root + "/api-logs";

    public const string MerchantIntegrations = Root + "/merchant-integrations";
    public const string ProviderIntegrations = Root + "/provider-integrations";
    public const string ProviderCredentials = Root + "/provider-credentials";
    public const string ProviderEndpoints = Root + "/provider-endpoints";
    public const string ProviderCapabilities = Root + "/provider-capabilities";
    public const string IntegrationHealth = Root + "/integration-health";
    public const string SystemSettings = Root + "/system-settings";

    public const string Admin = Root + "/admin";
    public const string AdminMerchants = Admin + "/merchants";
    public const string FeatureFlags = Root + "/feature-flags";
    public const string ConfigurationVersions = Root + "/configuration-versions";
    public const string OperationalAlerts = Root + "/operational-alerts";
    public const string AdminDashboard = Root + "/admin/dashboard";
    public const string DocumentTypes = Root + "/document-types";
    public const string InternalDocumentTypes = "internal/v1/document-types";
    public const string InternalSystemConfig = "internal/v1/system-config";
    public const string Audit = Root + "/audit";
    public const string MaintenanceWindows = Root + "/maintenance-windows";
}