using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AllTech.Admin.Infrastructure.Models.Fees;

namespace AllTech.Admin.Infrastructure.Configurations.Fees;

// Fee tables keep EF default PascalCase naming, matching ApprovalRequests / AdminOutbox.

public class FeePlanConfiguration : IEntityTypeConfiguration<FeePlan>
{
    public void Configure(EntityTypeBuilder<FeePlan> e)
    {
        e.ToTable("FeePlans", t => t.HasCheckConstraint(
            "CK_FeePlans_Status",
            "\"Status\" IN ('draft','active','suspended','archived')"));
        e.Property(p => p.PlanCode).HasMaxLength(64).IsRequired();
        e.Property(p => p.Name).HasMaxLength(150).IsRequired();
        e.Property(p => p.Description).HasMaxLength(1000);
        e.Property(p => p.InternalNotes).HasMaxLength(2000);
        e.Property(p => p.Status).HasMaxLength(32).IsRequired();
        e.Property(p => p.SupportedCurrencies).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        e.Property(p => p.MerchantCategories).HasColumnType("jsonb").HasDefaultValueSql("'[]'::jsonb");
        e.HasIndex(p => p.PlanCode).IsUnique();
        e.HasIndex(p => p.Status);
        e.HasMany(p => p.Versions).WithOne(v => v.FeePlan).HasForeignKey(v => v.FeePlanId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class FeePlanVersionConfiguration : IEntityTypeConfiguration<FeePlanVersion>
{
    public void Configure(EntityTypeBuilder<FeePlanVersion> e)
    {
        e.ToTable("FeePlanVersions", t => t.HasCheckConstraint(
            "CK_FeePlanVersions_Status",
            "\"Status\" IN ('draft','pending_approval','scheduled','active','retired','rejected')"));
        e.Property(v => v.Status).HasMaxLength(32).IsRequired();
        e.Property(v => v.ChangeSummary).HasMaxLength(1000);
        e.Property(v => v.Snapshot).HasColumnType("jsonb");
        e.Property(v => v.RowVersion).IsConcurrencyToken();
        e.HasIndex(v => new { v.FeePlanId, v.VersionNumber }).IsUnique();
        e.HasIndex(v => v.Status);
        e.HasIndex(v => v.ApprovalRequestId);
        e.HasMany(v => v.Rules).WithOne(r => r.FeePlanVersion).HasForeignKey(r => r.FeePlanVersionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class FeeRuleConfiguration : IEntityTypeConfiguration<FeeRule>
{
    public void Configure(EntityTypeBuilder<FeeRule> e)
    {
        e.ToTable("FeeRules", t =>
        {
            t.HasCheckConstraint("CK_FeeRules_TransactionType",
                "\"TransactionType\" IN ('payment','refund','payout')");
            t.HasCheckConstraint("CK_FeeRules_CalculationType",
                "\"CalculationType\" IN ('percentage','fixed','percentage_plus_fixed','tiered')");
            t.HasCheckConstraint("CK_FeeRules_FeeBearer",
                "\"FeeBearer\" IN ('merchant','customer','split')");
            t.HasCheckConstraint("CK_FeeRules_Status",
                "\"Status\" IN ('active','inactive')");
            t.HasCheckConstraint("CK_FeeRules_PercentageBps",
                "\"PercentageBps\" IS NULL OR (\"PercentageBps\" >= 0 AND \"PercentageBps\" <= 10000)");
        });
        e.Property(r => r.Name).HasMaxLength(150).IsRequired();
        e.Property(r => r.TransactionType).HasMaxLength(32).IsRequired();
        e.Property(r => r.PaymentMethod).HasMaxLength(32);
        e.Property(r => r.ProviderCode).HasMaxLength(64);
        e.Property(r => r.Currency).HasMaxLength(3).IsRequired();
        e.Property(r => r.CalculationType).HasMaxLength(32).IsRequired();
        e.Property(r => r.FeeBearer).HasMaxLength(16).IsRequired();
        e.Property(r => r.Status).HasMaxLength(16).IsRequired();
        e.Property(r => r.Tiers).HasColumnType("jsonb");
        e.HasIndex(r => r.FeePlanVersionId);
    }
}

public class MerchantFeeOverrideConfiguration : IEntityTypeConfiguration<MerchantFeeOverride>
{
    public void Configure(EntityTypeBuilder<MerchantFeeOverride> e)
    {
        e.ToTable("MerchantFeeOverrides", t => t.HasCheckConstraint(
            "CK_MerchantFeeOverrides_Status",
            "\"Status\" IN ('pending_approval','active','expired','revoked','rejected')"));
        e.Property(o => o.MerchantNameSnapshot).HasMaxLength(200);
        e.Property(o => o.Reason).HasMaxLength(1000).IsRequired();
        e.Property(o => o.Status).HasMaxLength(32).IsRequired();
        e.HasIndex(o => new { o.MerchantId, o.Status });
        e.HasIndex(o => o.ApprovalRequestId);
        e.HasOne(o => o.FeeRule).WithMany().HasForeignKey(o => o.FeeRuleId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ProviderFeeScheduleConfiguration : IEntityTypeConfiguration<ProviderFeeSchedule>
{
    public void Configure(EntityTypeBuilder<ProviderFeeSchedule> e)
    {
        e.ToTable("ProviderFeeSchedules", t => t.HasCheckConstraint(
            "CK_ProviderFeeSchedules_Status",
            "\"Status\" IN ('draft','pending_approval','scheduled','active','retired','rejected')"));
        e.Property(s => s.ProviderCode).HasMaxLength(64).IsRequired();
        e.Property(s => s.Name).HasMaxLength(150).IsRequired();
        e.Property(s => s.Currency).HasMaxLength(3).IsRequired();
        e.Property(s => s.Status).HasMaxLength(32).IsRequired();
        e.Property(s => s.Notes).HasMaxLength(2000);
        e.Property(s => s.RowVersion).IsConcurrencyToken();
        e.HasIndex(s => new { s.ProviderCode, s.VersionNumber }).IsUnique();
        e.HasIndex(s => s.ApprovalRequestId);
        e.HasMany(s => s.Rules).WithOne(r => r.Schedule).HasForeignKey(r => r.ScheduleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class ProviderFeeRuleConfiguration : IEntityTypeConfiguration<ProviderFeeRule>
{
    public void Configure(EntityTypeBuilder<ProviderFeeRule> e)
    {
        e.ToTable("ProviderFeeRules", t =>
        {
            t.HasCheckConstraint("CK_ProviderFeeRules_CalculationType",
                "\"CalculationType\" IN ('percentage','fixed','percentage_plus_fixed','tiered')");
            t.HasCheckConstraint("CK_ProviderFeeRules_PercentageBps",
                "\"PercentageBps\" IS NULL OR (\"PercentageBps\" >= 0 AND \"PercentageBps\" <= 10000)");
        });
        e.Property(r => r.PaymentMethod).HasMaxLength(32);
        e.Property(r => r.TransactionType).HasMaxLength(32).IsRequired();
        e.Property(r => r.CalculationType).HasMaxLength(32).IsRequired();
        e.HasIndex(r => r.ScheduleId);
    }
}
