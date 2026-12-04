using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Infrastructure.Models;
using AllTech.Payments.Infrastructure.Models.Providers;
namespace AllTech.Payments.Infrastructure.DataContexts;

public class PaymentDbContext(DbContextOptions<PaymentDbContext> options) : DbContext(options)
{

    public DbSet<PaymentIntent> PaymentIntents => Set<PaymentIntent>();
    public DbSet<PaymentAttempt> PaymentAttempts => Set<PaymentAttempt>();
    public DbSet<Transaction> Transactions => Set<Transaction>();

    // --- Transaction event timeline (PAY-01-T09, append-only) ---
    public DbSet<TransactionEvent> TransactionEvents => Set<TransactionEvent>();

    // --- Checkout ---
    public DbSet<CheckoutSession> CheckoutSessions => Set<CheckoutSession>();

    // --- Payment links ---
    public DbSet<PaymentLink> PaymentLinks => Set<PaymentLink>();
    public DbSet<PaymentLinkLineItem> PaymentLinkLineItems => Set<PaymentLinkLineItem>();
    public DbSet<PaymentLinkInvite> PaymentLinkInvites => Set<PaymentLinkInvite>();

    // --- Settlement ---
    public DbSet<SettlementBatch> SettlementBatches => Set<SettlementBatch>();
    public DbSet<SettlementBatchItem> SettlementBatchItems => Set<SettlementBatchItem>();

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<PaymentMethod> PaymentMethods => Set<PaymentMethod>();
    public DbSet<PaymentToken> PaymentTokens => Set<PaymentToken>();
    public DbSet<NetworkToken> NetworkTokens => Set<NetworkToken>();

    public DbSet<RoutingRule> RoutingRules => Set<RoutingRule>();

    public DbSet<RiskRule> RiskRules => Set<RiskRule>();
    public DbSet<SanctionsScreening> SanctionsScreenings => Set<SanctionsScreening>();
    public DbSet<VelocityCounter> VelocityCounters => Set<VelocityCounter>();

    // --- Risk Cases ---
    public DbSet<RiskCase> RiskCases => Set<RiskCase>();
    public DbSet<RiskEvidence> RiskEvidences => Set<RiskEvidence>();

    public DbSet<FeePlan> FeePlans => Set<FeePlan>();
    public DbSet<FeeRule> FeeRules => Set<FeeRule>();
    public DbSet<MerchantFeeAssignment> MerchantFeeAssignments => Set<MerchantFeeAssignment>();
    public DbSet<MerchantFeeInvoice> MerchantFeeInvoices => Set<MerchantFeeInvoice>();

    public DbSet<LedgerAccount> LedgerAccounts => Set<LedgerAccount>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<Payout> Payouts => Set<Payout>();
    public DbSet<ReconciliationStatement> ReconciliationStatements => Set<ReconciliationStatement>();
    public DbSet<ReconciliationItem> ReconciliationItems => Set<ReconciliationItem>();

    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<QrCode> QrCodes => Set<QrCode>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<ProviderIntegration> ProviderIntegrations => Set<ProviderIntegration>();
    public DbSet<MerchantIntegration> MerchantIntegrations => Set<MerchantIntegration>();
    public DbSet<ProviderCredential> ProviderCredentials => Set<ProviderCredential>();
    public DbSet<ProviderEndpoint> ProviderEndpoints => Set<ProviderEndpoint>();
    public DbSet<ProviderCapability> ProviderCapabilities => Set<ProviderCapability>();
    public DbSet<ProviderHealthCheck> ProviderHealthChecks => Set<ProviderHealthCheck>();
    public DbSet<IntegrationLimit> IntegrationLimits => Set<IntegrationLimit>();
    public DbSet<IntegrationIpRule> IntegrationIpRules => Set<IntegrationIpRule>();
    public DbSet<IntegrationSecuritySetting> IntegrationSecuritySettings => Set<IntegrationSecuritySetting>();
    public DbSet<MerchantIntegrationEnvironment> MerchantIntegrationEnvironments => Set<MerchantIntegrationEnvironment>();

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("payment");

        modelBuilder.Entity<PaymentIntent>(e =>
        {
            // Convenience aliases over real columns; they must not be mapped as their own columns.
            e.Ignore(i => i.AmountMinorUnits);
            e.Ignore(i => i.Title);
            e.Ignore(i => i.OrderReference);

            e.HasIndex(i => new { i.MerchantId, i.IdempotencyKey })
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL");
            e.HasIndex(i => new { i.MerchantId, i.CreatedAtUtc });
            e.HasIndex(i => new { i.MerchantId, i.IsSandbox });
            e.HasIndex(i => i.PaymentLinkId)
                .HasFilter("\"PaymentLinkId\" IS NOT NULL");
            e.Property(i => i.Currency).HasMaxLength(3);
            e.Property(i => i.Metadata).HasColumnType("jsonb");
        });

        modelBuilder.Entity<PaymentAttempt>(e =>
        {
            // Convenience aliases over real columns; they must not be mapped as their own columns.
            e.Ignore(a => a.AmountMinorUnits);
            e.Ignore(a => a.ProviderTransactionId);
            e.Ignore(a => a.CompletedAtUtc);
            e.Ignore(a => a.ErrorCode);
            e.Ignore(a => a.ErrorMessage);

            e.HasIndex(a => a.PaymentIntentId);
            e.HasOne(a => a.PaymentIntent)
                .WithMany(i => i.Attempts)
                .HasForeignKey(a => a.PaymentIntentId)
                .OnDelete(DeleteBehavior.Cascade);
            e.Property(a => a.ProviderResponse).HasColumnType("jsonb");
            e.HasIndex(a => new { a.IsSettled, a.Status });
        });

        // --- CheckoutSession ---
        modelBuilder.Entity<CheckoutSession>(entity =>
        {
            entity.HasIndex(e => e.Token).IsUnique();
            entity.Property(e => e.Token).HasMaxLength(64);
            entity.HasOne(e => e.PaymentIntent)
                  .WithMany()
                  .HasForeignKey(e => e.PaymentIntentId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- PaymentLink ---
        modelBuilder.Entity<PaymentLink>(entity =>
        {
            entity.HasIndex(e => e.Slug).IsUnique();
            entity.HasIndex(e => new { e.MerchantId, e.CreatedAtUtc });
            entity.Property(e => e.Slug).HasMaxLength(64);
            entity.Property(e => e.Currency).HasMaxLength(3);
            entity.Property(e => e.Status).HasMaxLength(16);
            entity.HasMany(e => e.LineItems)
                  .WithOne(i => i.PaymentLink)
                  .HasForeignKey(i => i.PaymentLinkId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.Invites)
                  .WithOne(i => i.PaymentLink)
                  .HasForeignKey(i => i.PaymentLinkId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- SettlementBatch ---
        modelBuilder.Entity<SettlementBatch>(entity =>
        {
            entity.HasIndex(e => e.BatchReference).IsUnique();
            entity.Property(e => e.Currency).HasMaxLength(3);
        });

        // --- SettlementBatchItem ---
        modelBuilder.Entity<SettlementBatchItem>(entity =>
        {
            entity.HasOne(e => e.SettlementBatch)
                  .WithMany(b => b.Items)
                  .HasForeignKey(e => e.SettlementBatchId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.PaymentAttempt)
                  .WithMany()
                  .HasForeignKey(e => e.PaymentAttemptId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.Property(e => e.Currency).HasMaxLength(3);
        });

        modelBuilder.Entity<Transaction>(e =>
        {
            e.HasIndex(t => new { t.MerchantId, t.CreatedAtUtc });
            e.Property(t => t.Metadata).HasColumnType("jsonb");
        });

        // --- TransactionEvent (PAY-01-T09): append-only, no FK by design so
        // audit history never cascade-deletes. ---
        modelBuilder.Entity<TransactionEvent>(e =>
        {
            e.HasIndex(t => new { t.PaymentIntentId, t.OccurredAtUtc });
            e.Property(t => t.EventType).HasMaxLength(64);
            e.Property(t => t.ActorType).HasMaxLength(16);
            e.Property(t => t.PayloadJson).HasColumnType("jsonb");
            e.Property(t => t.PayloadHash).HasMaxLength(64);
        });

        modelBuilder.Entity<Customer>(e =>
        {
            e.HasIndex(c => new { c.MerchantId, c.Email })
                .IsUnique()
                .HasFilter("\"DeletedAt\" IS NULL AND \"Email\" IS NOT NULL");
            e.HasIndex(c => new { c.MerchantId, c.ExternalRef })
                .HasFilter("\"ExternalRef\" IS NOT NULL");
            e.Property(c => c.Metadata).HasColumnType("jsonb");
        });

        modelBuilder.Entity<PaymentMethod>(e =>
        {
            e.HasIndex(m => m.CustomerId).HasFilter("\"DeletedAt\" IS NULL");
            e.Property(m => m.Metadata).HasColumnType("jsonb");
        });

        modelBuilder.Entity<PaymentToken>(e =>
        {
            e.HasIndex(t => t.Token).IsUnique();
            e.Property(t => t.Metadata).HasColumnType("jsonb");
        });

        modelBuilder.Entity<LedgerAccount>(e =>
        {
            e.HasIndex(a => new { a.MerchantId, a.Type, a.Currency }).IsUnique();
        });

        modelBuilder.Entity<VelocityCounter>(e =>
        {
            e.HasIndex(v => new { v.MerchantId, v.CounterKey, v.WindowStart, v.WindowSeconds }).IsUnique();
        });

        modelBuilder.Entity<MerchantFeeInvoice>(e =>
        {
            e.HasIndex(i => i.InvoiceNumber).IsUnique();
        });

        modelBuilder.Entity<RoutingRule>(e =>
        {
            e.Property(r => r.Conditions).HasColumnType("jsonb");
            e.Property(r => r.ProviderOrder).HasColumnType("jsonb");
        });

        modelBuilder.Entity<RiskRule>(e =>
        {
            e.Property(r => r.Conditions).HasColumnType("jsonb");
        });

        modelBuilder.Entity<SanctionsScreening>(e =>
        {
            e.Property(s => s.MatchDetails).HasColumnType("jsonb");
        });

        modelBuilder.Entity<FeeRule>(e =>
        {
            e.Property(f => f.Tiers).HasColumnType("jsonb");
        });

        modelBuilder.Entity<Payout>(e =>
        {
            e.Property(p => p.Metadata).HasColumnType("jsonb");
            e.HasIndex(p => new { p.MerchantId, p.IdempotencyKey })
                .IsUnique()
                .HasFilter("\"IdempotencyKey\" IS NOT NULL");
        });

        modelBuilder.Entity<ReconciliationStatement>(e =>
        {
            e.HasIndex(r => new { r.ProviderCode, r.StatementDate, r.MerchantId });
            e.HasIndex(r => r.Status);
        });

        modelBuilder.Entity<ReconciliationItem>(e =>
        {
            e.HasIndex(r => r.StatementId);
            e.HasIndex(r => r.MatchStatus);
            e.HasIndex(r => r.ProviderTransactionId);
            e.HasIndex(r => r.MatchedTransactionId).HasFilter("\"MatchedTransactionId\" IS NOT NULL");
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.HasIndex(m => m.EventId).IsUnique();
            e.HasIndex(m => new { m.Status, m.NextAttemptAtUtc });
            e.HasIndex(m => m.MerchantId);
            e.Property(m => m.PayloadJson).HasColumnType("jsonb");
        });

        // --- RiskCase ---
        modelBuilder.Entity<RiskCase>(e =>
        {
            e.HasIndex(r => new { r.MerchantId, r.Status });
            e.HasIndex(r => r.PaymentIntentId)
                .HasFilter("\"PaymentIntentId\" IS NOT NULL");
            e.Property(r => r.CaseType).HasMaxLength(32);
            e.Property(r => r.Status).HasMaxLength(32);
        });

        // --- RiskEvidence ---
        modelBuilder.Entity<RiskEvidence>(e =>
        {
            e.HasOne(ev => ev.RiskCase)
              .WithMany(rc => rc.Evidences)
              .HasForeignKey(ev => ev.RiskCaseId)
              .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(ev => ev.RiskCaseId);
            e.Property(ev => ev.FileName).HasMaxLength(512);
            e.Property(ev => ev.MimeType).HasMaxLength(128);
        });

        // --- ProviderIntegration ---
        modelBuilder.Entity<ProviderIntegration>(e =>
        {
            e.HasIndex(p => p.ProviderCode).IsUnique();
        });

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentDbContext).Assembly);
    }
}
