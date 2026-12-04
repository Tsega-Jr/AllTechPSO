using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Infrastructure.Models;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Infrastructure.DataContexts;

public class AdminDbContext(DbContextOptions<AdminDbContext> options) : DbContext(options)
{
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<FeatureFlag> FeatureFlags => Set<FeatureFlag>();
    public DbSet<FeatureFlagOverride> FeatureFlagOverrides => Set<FeatureFlagOverride>();
    public DbSet<ConfigurationVersion> ConfigurationVersions => Set<ConfigurationVersion>();
    public DbSet<OperationalAlert> OperationalAlerts => Set<OperationalAlert>();
    public DbSet<MaintenanceWindow> MaintenanceWindows => Set<MaintenanceWindow>();
    public DbSet<ApprovalRequest> ApprovalRequests => Set<ApprovalRequest>();
    public DbSet<ApprovalDecision> ApprovalDecisions => Set<ApprovalDecision>();
    public DbSet<AdminOutbox> AdminOutbox => Set<AdminOutbox>();
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<MerchantSettings> MerchantSettings => Set<MerchantSettings>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ApprovalPolicy> ApprovalPolicies => Set<ApprovalPolicy>();

    // Fee management (configured in Configurations/Fees)
    public DbSet<FeePlan> FeePlans => Set<FeePlan>();
    public DbSet<FeePlanVersion> FeePlanVersions => Set<FeePlanVersion>();
    public DbSet<FeeRule> FeeRules => Set<FeeRule>();
    public DbSet<MerchantFeeOverride> MerchantFeeOverrides => Set<MerchantFeeOverride>();
    public DbSet<ProviderFeeSchedule> ProviderFeeSchedules => Set<ProviderFeeSchedule>();
    public DbSet<ProviderFeeRule> ProviderFeeRules => Set<ProviderFeeRule>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("admin");

        modelBuilder.Entity<SystemSetting>(e =>
        {
            e.HasKey(s => s.Key);
            e.Property(s => s.Key).HasMaxLength(256);
            e.Property(s => s.Value).HasColumnType("jsonb");
        });

        modelBuilder.Entity<FeatureFlag>(e =>
        {
            e.HasIndex(f => f.Code).IsUnique();
            e.HasMany(f => f.Overrides).WithOne(o => o.Flag).HasForeignKey(o => o.FlagId);
        });

        modelBuilder.Entity<ConfigurationVersion>(e =>
        {
            e.HasIndex(c => new { c.ConfigKey, c.MerchantId, c.Version }).IsUnique();
            e.Property(c => c.Value).HasColumnType("jsonb");
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ConfigurationVersions_Status",
                "\"Status\" IN ('draft', 'pending_approval', 'active', 'retired')"));
        });

        modelBuilder.Entity<OperationalAlert>(e =>
        {
            e.Property(a => a.Payload).HasColumnType("jsonb");
            e.ToTable(t =>
            {
                t.HasCheckConstraint(
                    "CK_OperationalAlerts_Severity",
                    "\"Severity\" IN ('info', 'warning', 'critical')");
                t.HasCheckConstraint(
                    "CK_OperationalAlerts_Status",
                    "\"Status\" IN ('open', 'acknowledged', 'resolved')");
            });
        });

        modelBuilder.Entity<MaintenanceWindow>(e =>
        {
            e.Property(w => w.Scope).HasMaxLength(64);
            e.Property(w => w.Message).HasMaxLength(512);
            e.HasIndex(w => new { w.StartsAtUtc, w.EndsAtUtc });
        });

        modelBuilder.Entity<ApprovalRequest>(e =>
        {
            e.Property(a => a.ProposalJson).HasColumnType("jsonb");
            e.Property(a => a.CurrentJson).HasColumnType("jsonb");
            e.Property(a => a.ActionType).HasMaxLength(128);
            e.Property(a => a.TargetModule).HasMaxLength(64);
            e.Property(a => a.TargetEntityType).HasMaxLength(128);
            e.Property(a => a.Currency).HasMaxLength(3);
            e.Property(a => a.RowVersion).IsConcurrencyToken();
            e.Property(a => a.RequestedByRoles).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
            e.Property(a => a.PolicySnapshot).HasColumnType("jsonb");
            e.Property(a => a.Priority).HasMaxLength(16).HasDefaultValue("medium");
            e.HasIndex(a => new { a.Status, a.RequestedBy });
            e.HasIndex(a => new { a.ActionType, a.TargetEntityId });
            e.HasMany(a => a.Decisions).WithOne(d => d.Approval).HasForeignKey(d => d.ApprovalId);
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ApprovalRequests_Status",
                "\"Status\" IN ('pending','approved','rejected','cancelled','expired','changes_requested')"));
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ApprovalRequests_Priority",
                "\"Priority\" IN ('low','medium','high','critical')"));
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ApprovalRequests_ExecutionState",
                "\"ExecutionState\" IN ('not_started','applying','applied','failed','rejected_by_owner')"));
        });

        modelBuilder.Entity<ApprovalDecision>(e =>
        {
            e.Property(d => d.Decision).HasMaxLength(32);
            e.Property(d => d.IpAddress).HasMaxLength(64);
            e.HasIndex(d => d.ApprovalId);
            e.ToTable(t => t.HasCheckConstraint(
                "CK_ApprovalDecisions_Decision",
                "\"Decision\" IN ('approved','rejected','cancelled','changes_requested')"));
        });

        modelBuilder.Entity<AdminOutbox>(e =>
        {
            e.Property(o => o.PayloadJson).HasColumnType("jsonb");
            e.Property(o => o.TargetModule).HasMaxLength(64);
            e.Property(o => o.IdempotencyKey).HasMaxLength(128);
            e.HasIndex(o => new { o.Status, o.NextAttemptAtUtc });
            e.HasIndex(o => o.IdempotencyKey).IsUnique();
            e.ToTable(t => t.HasCheckConstraint(
                "CK_AdminOutbox_Status",
                "\"Status\" IN ('pending','processing','delivered','failed','dead')"));
        });

        modelBuilder.Entity<DocumentType>(e =>
        {
            e.ToTable("document_types", t =>
            {
                t.HasCheckConstraint("chk_document_types_module",
                    "module IN ('merchant', 'identity', 'payment', 'admin', 'shared')");
                t.HasCheckConstraint("chk_document_types_max_file_size",
                    "max_file_size_bytes > 0");
                t.HasCheckConstraint("chk_document_types_extensions_array",
                    "jsonb_typeof(allowed_extensions) = 'array'");
                t.HasCheckConstraint("chk_document_types_mime_types_array",
                    "jsonb_typeof(allowed_mime_types) = 'array'");
            });

            e.Property(d => d.Id).HasColumnName("id");
            e.Property(d => d.Name).HasColumnName("name").HasMaxLength(150).IsRequired();
            e.Property(d => d.Module).HasColumnName("module").HasMaxLength(50).IsRequired();
            e.Property(d => d.DocumentCategory).HasColumnName("document_category").HasConversion<string>().HasMaxLength(32).IsRequired();
            e.Property(d => d.AllowedExtensions).HasColumnName("allowed_extensions").HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb");
            e.Property(d => d.AllowedMimeTypes).HasColumnName("allowed_mime_types").HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb");
            e.Property(d => d.MaxFileSizeBytes).HasColumnName("max_file_size_bytes");
            e.Property(d => d.IsActive).HasColumnName("is_active").HasDefaultValue(true);
            e.Property(d => d.IsRequired).HasColumnName("is_required").HasDefaultValue(true);
            e.Property(d => d.Description).HasColumnName("description");
            e.Property(d => d.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("NOW()");
            e.Property(d => d.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired().HasDefaultValueSql("NOW()");

            e.HasIndex(d => d.Name).IsUnique();
            e.HasIndex(d => d.Module);
        });

        modelBuilder.Entity<MerchantSettings>(e =>
        {
            e.ToTable("merchant_settings");
            e.Property(s => s.Id).HasColumnName("id");
            e.Property(s => s.MerchantId).HasColumnName("merchant_id").IsRequired();
            e.Property(s => s.MaxPerTransaction).HasColumnName("max_per_transaction").HasPrecision(18, 2);
            e.Property(s => s.DailyLimit).HasColumnName("daily_limit").HasPrecision(18, 2);
            e.Property(s => s.AllowedCurrencies).HasColumnName("allowed_currencies").HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb");
            e.Property(s => s.EnabledPaymentMethods).HasColumnName("enabled_payment_methods").HasColumnType("jsonb")
                .HasDefaultValueSql("'[]'::jsonb");
            e.Property(s => s.FeePlanCode).HasColumnName("fee_plan_code").HasMaxLength(64).IsRequired();
            e.Property(s => s.FeePlanName).HasColumnName("fee_plan_name").HasMaxLength(150);
            e.Property(s => s.Version).HasColumnName("version").IsRequired();
            e.Property(s => s.Status).HasColumnName("status").HasMaxLength(32).IsRequired();
            e.Property(s => s.EffectiveFromUtc).HasColumnName("effective_from_utc").IsRequired();
            e.Property(s => s.EffectiveToUtc).HasColumnName("effective_to_utc");
            e.Property(s => s.CreatedBy).HasColumnName("created_by");
            e.Property(s => s.ApprovedBy).HasColumnName("approved_by");
            e.Property(s => s.ApprovedAtUtc).HasColumnName("approved_at_utc");
            e.Property(s => s.ApprovalRequestId).HasColumnName("approval_request_id");
            e.Property(s => s.ChangeReason).HasColumnName("change_reason").HasMaxLength(500);
            e.Property(s => s.CreatedAtUtc).HasColumnName("created_at_utc").HasDefaultValueSql("NOW()");
            e.Property(s => s.UpdatedAtUtc).HasColumnName("updated_at_utc").IsRequired().HasDefaultValueSql("NOW()");

            e.HasIndex(s => new { s.MerchantId, s.Version }).IsUnique();
            e.HasIndex(s => new { s.MerchantId, s.Status });
            e.ToTable(t => t.HasCheckConstraint(
                "CK_MerchantSettings_Status",
                "status IN ('draft', 'pending_approval', 'active', 'retired')"));
        });

        modelBuilder.Entity<AuditLog>(e =>
        {
            e.ToTable("audit_logs");
            e.HasIndex(a => a.EventId).IsUnique();
            e.HasIndex(a => new { a.OccurredAtUtc, a.SourceModule });
            e.HasIndex(a => new { a.ActorId, a.OccurredAtUtc });
            e.HasIndex(a => new { a.MerchantId, a.OccurredAtUtc });
            e.HasIndex(a => a.CorrelationId);
            e.Property(a => a.SourceModule).HasMaxLength(64);
            e.Property(a => a.ActorType).HasMaxLength(32);
            e.Property(a => a.ActorName).HasMaxLength(256);
            e.Property(a => a.Action).HasMaxLength(128);
            e.Property(a => a.EntityType).HasMaxLength(128);
            e.Property(a => a.EntityId).HasMaxLength(128);
            e.Property(a => a.Outcome).HasMaxLength(32);
            e.Property(a => a.IpAddress).HasMaxLength(64);
            e.Property(a => a.CorrelationId).HasMaxLength(128);
            e.Property(a => a.Before).HasColumnType("jsonb");
            e.Property(a => a.After).HasColumnType("jsonb");
            e.ToTable(t => t.HasCheckConstraint(
                "CK_AuditLogs_Outcome",
                "\"Outcome\" IN ('success','denied','failed')"));
            e.ToTable(t => t.HasCheckConstraint(
                "CK_AuditLogs_ActorType",
                "\"ActorType\" IN ('staff','merchant_user','system','provider')"));
        });

        modelBuilder.Entity<ApprovalPolicy>(e =>
        {
            e.HasKey(p => p.ActionType);
            e.Property(p => p.ActionType).HasMaxLength(128);
            e.Property(p => p.ProposerPermission).HasMaxLength(128);
            e.Property(p => p.ApproverPermission).HasMaxLength(128);
            e.Property(p => p.DisplayName).HasMaxLength(150);
            e.Property(p => p.TargetModule).HasMaxLength(64);
            e.Property(p => p.Description).HasMaxLength(1000);
            e.Property(p => p.IsActive).HasDefaultValue(true);
            e.Property(p => p.RowVersion).IsConcurrencyToken();
        });

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AdminDbContext).Assembly);
    }
}
