using Microsoft.EntityFrameworkCore;
using AllTech.Merchants.Infrastructure.Models;
using AllTech.Merchants.Infrastructure.Models.Developers;
namespace AllTech.Merchants.Infrastructure.DataContexts;

public class MerchantDbContext(DbContextOptions<MerchantDbContext> options) : DbContext(options)
{

    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Merchant> Merchants => Set<Merchant>();
    public DbSet<MerchantHierarchy> MerchantHierarchies => Set<MerchantHierarchy>();
    public DbSet<MerchantUser> MerchantUsers => Set<MerchantUser>();
    public DbSet<MerchantApplication> MerchantApplications => Set<MerchantApplication>();
    public DbSet<MerchantDocument> MerchantDocuments => Set<MerchantDocument>();
    public DbSet<BeneficialOwner> BeneficialOwners => Set<BeneficialOwner>();
    public DbSet<ComplianceReview> ComplianceReviews => Set<ComplianceReview>();
    public DbSet<MerchantLimit> MerchantLimits => Set<MerchantLimit>();
    public DbSet<MerchantIntegration> MerchantIntegrations => Set<MerchantIntegration>();
    public DbSet<MerchantStatusHistory> MerchantStatusHistories => Set<MerchantStatusHistory>();
    public DbSet<MerchantFeeInvoice> MerchantFeeInvoices => Set<MerchantFeeInvoice>();
    public DbSet<SettlementAccount> SettlementAccounts => Set<SettlementAccount>();
    public DbSet<MerchantAuditLog> MerchantAuditLogs => Set<MerchantAuditLog>();

    public DbSet<Developer> Developers => Set<Developer>();
    public DbSet<DeveloperApplication> Applications => Set<DeveloperApplication>();
    public DbSet<ApplicationEnvironment> ApplicationEnvironments => Set<ApplicationEnvironment>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<ApiScope> ApiScopes => Set<ApiScope>();
    public DbSet<ApiKeyScope> ApiKeyScopes => Set<ApiKeyScope>();
    public DbSet<SandboxAccount> SandboxAccounts => Set<SandboxAccount>();
    public DbSet<SandboxTransaction> SandboxTransactions => Set<SandboxTransaction>();
    public DbSet<ApiRequestLog> ApiRequestLogs => Set<ApiRequestLog>();
    public DbSet<ApiUsage> ApiUsages => Set<ApiUsage>();
    public DbSet<WebhookEndpoint> WebhookEndpoints => Set<WebhookEndpoint>();
    public DbSet<WebhookSubscription> WebhookSubscriptions => Set<WebhookSubscription>();
    public DbSet<WebhookDelivery> WebhookDeliveries => Set<WebhookDelivery>();
    public DbSet<WebhookDeliveryAttempt> WebhookDeliveryAttempts => Set<WebhookDeliveryAttempt>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("merchant");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MerchantDbContext).Assembly);
    }
}