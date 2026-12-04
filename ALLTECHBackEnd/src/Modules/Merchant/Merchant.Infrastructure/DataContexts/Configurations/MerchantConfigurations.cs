using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AllTech.Merchants.Infrastructure.Models;

namespace AllTech.Merchants.Infrastructure.DataContexts.Configurations;

public class OrganizationConfiguration : IEntityTypeConfiguration<Organization>
{
    public void Configure(EntityTypeBuilder<Organization> builder)
    {
        builder.ToTable("Organizations");
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Name).HasMaxLength(200).IsRequired();
        builder.Property(o => o.LegalName).HasMaxLength(200);
        builder.Property(o => o.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(o => o.Country).HasMaxLength(2);
        builder.Property(o => o.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(o => o.Name);
        builder.HasIndex(o => o.Status);
        builder.HasIndex(o => o.CreatedAtUtc);

        builder.HasMany(o => o.Merchants)
            .WithOne()
            .HasForeignKey(m => m.OrganizationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(o => o.Users)
            .WithOne()
            .HasForeignKey(u => u.OrganizationId)
            .IsRequired(false)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MerchantConfiguration : IEntityTypeConfiguration<Merchant>
{
    public void Configure(EntityTypeBuilder<Merchant> builder)
    {
        builder.ToTable("Merchants");
        builder.HasKey(m => m.Id);

        builder.Property(m => m.Name).HasMaxLength(200).IsRequired();
        builder.Property(m => m.LegalName).HasMaxLength(200);
        builder.Property(m => m.TradingName).HasMaxLength(200);
        builder.Property(m => m.LegalEntityType).HasConversion<string>().HasMaxLength(64).IsRequired();
        builder.Property(m => m.RegistrationNumber).HasMaxLength(100);
        builder.Property(m => m.BusinessSector).HasMaxLength(100);
        builder.Property(m => m.PhysicalAddress).HasMaxLength(500);
        builder.Property(m => m.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(m => m.RiskTier).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(m => m.Mcc).HasMaxLength(4);
        builder.Property(m => m.DefaultCurrency).HasMaxLength(3).IsRequired();
        builder.Property(m => m.Country).HasMaxLength(2).IsRequired();
        builder.Property(m => m.SettlementCurrency).HasMaxLength(3).IsRequired();
        builder.Property(m => m.Website).HasMaxLength(500);
        builder.Property(m => m.SupportEmail).HasMaxLength(320);
        builder.Property(m => m.SupportPhone).HasMaxLength(32);
        builder.Property(m => m.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(m => m.OrganizationId);
        builder.HasIndex(m => m.ParentMerchantId);
        builder.HasIndex(m => m.Status);
        builder.HasIndex(m => m.Name);
        builder.HasIndex(m => m.CreatedAtUtc);

        builder.HasMany(m => m.ChildMerchants)
            .WithOne()
            .HasForeignKey(m => m.ParentMerchantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(m => m.Users)
            .WithOne()
            .HasForeignKey(u => u.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.Applications)
            .WithOne()
            .HasForeignKey(a => a.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.Documents)
            .WithOne()
            .HasForeignKey(d => d.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.BeneficialOwners)
            .WithOne()
            .HasForeignKey(b => b.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.ComplianceReviews)
            .WithOne()
            .HasForeignKey(c => c.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.Limits)
            .WithOne()
            .HasForeignKey(l => l.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.Integrations)
            .WithOne()
            .HasForeignKey(i => i.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.StatusHistory)
            .WithOne(h => h.Merchant)
            .HasForeignKey(h => h.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(m => m.FeeInvoices)
            .WithOne(i => i.Merchant)
            .HasForeignKey(i => i.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MerchantHierarchyConfiguration : IEntityTypeConfiguration<MerchantHierarchy>
{
    public void Configure(EntityTypeBuilder<MerchantHierarchy> builder)
    {
        builder.ToTable("MerchantHierarchies");
        builder.HasKey(h => h.Id);

        builder.Property(h => h.Relationship).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasIndex(h => new { h.ParentId, h.ChildId }).IsUnique();
        builder.HasIndex(h => h.ChildId);
    }
}

public class MerchantUserConfiguration : IEntityTypeConfiguration<MerchantUser>
{
    public void Configure(EntityTypeBuilder<MerchantUser> builder)
    {
        builder.ToTable("MerchantUsers");
        builder.HasKey(mu => mu.Id);

        builder.Property(mu => mu.Email).HasMaxLength(320).IsRequired();
        builder.Property(mu => mu.FullName).HasMaxLength(200);
        builder.Property(mu => mu.Phone).HasMaxLength(32);
        // Enforce phone uniqueness across merchant users
        builder.HasIndex(mu => mu.Phone).IsUnique();
        builder.Property(mu => mu.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(mu => mu.Role).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(mu => mu.IsHead).HasDefaultValue(false).IsRequired();
        builder.Property(mu => mu.InvitationToken).HasMaxLength(128);
        builder.Property(mu => mu.MfaMethod).HasMaxLength(32);

        builder.HasIndex(mu => new { mu.OrganizationId, mu.Email }).IsUnique();
        builder.HasIndex(mu => mu.MerchantId);
        builder.HasIndex(mu => mu.UserId);
        builder.HasIndex(mu => mu.Status);
        builder.HasIndex(mu => mu.InvitationToken);

        // Enforce strictly one active Owner per merchant
        builder.HasIndex(mu => mu.MerchantId, "IX_MerchantUsers_MerchantId_SingleActiveOwner")
            .IsUnique()
            .HasFilter("\"MerchantId\" IS NOT NULL AND \"Role\" = 'Owner' AND \"Status\" = 'Active'");

        // Enforce at most one active Department Head per role per merchant
        builder.HasIndex(mu => new { mu.MerchantId, mu.Role })
            .IsUnique()
            .HasFilter("\"MerchantId\" IS NOT NULL AND \"IsHead\" = TRUE AND \"Status\" = 'Active'");
    }
}

public class MerchantApplicationConfiguration : IEntityTypeConfiguration<MerchantApplication>
{
    public void Configure(EntityTypeBuilder<MerchantApplication> builder)
    {
        builder.ToTable("MerchantApplications");
        builder.HasKey(ma => ma.Id);

        builder.Property(ma => ma.ApplicationType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(ma => ma.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(ma => ma.DecisionReason).HasMaxLength(2000);
        builder.Property(ma => ma.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(ma => ma.MerchantId);
        builder.HasIndex(ma => ma.ApplicationType);
        builder.HasIndex(ma => ma.Status);
        builder.HasIndex(ma => ma.CreatedAtUtc);

        builder.HasMany(ma => ma.Documents)
            .WithOne()
            .HasForeignKey(d => d.ApplicationId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasMany(ma => ma.ComplianceReviews)
            .WithOne()
            .HasForeignKey(c => c.ApplicationId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class MerchantDocumentConfiguration : IEntityTypeConfiguration<MerchantDocument>
{
    public void Configure(EntityTypeBuilder<MerchantDocument> builder)
    {
        builder.ToTable("MerchantDocuments");
        builder.HasKey(md => md.Id);

        builder.Property(md => md.DocumentType).HasMaxLength(64).IsRequired();
        builder.Property(md => md.FileName).HasMaxLength(300);
        builder.Property(md => md.StorageRef).HasMaxLength(1000).IsRequired();
        builder.Property(md => md.MimeType).HasMaxLength(100);
        builder.Property(md => md.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(md => md.Remark).HasMaxLength(1000);
        builder.Property(md => md.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(md => md.MerchantId);
        builder.HasIndex(md => md.ApplicationId);
        builder.HasIndex(md => md.Status);
        builder.HasIndex(md => md.DocumentType);
    }
}

public class BeneficialOwnerConfiguration : IEntityTypeConfiguration<BeneficialOwner>
{
    public void Configure(EntityTypeBuilder<BeneficialOwner> builder)
    {
        builder.ToTable("BeneficialOwners");
        builder.HasKey(b => b.Id);

        builder.Property(b => b.FullName).HasMaxLength(200).IsRequired();
        builder.Property(b => b.OwnershipPercentage).HasPrecision(5, 2);
        builder.Property(b => b.Nationality).HasMaxLength(2);
        builder.Property(b => b.IdType).HasMaxLength(64);
        builder.Property(b => b.IdNumberHash).HasMaxLength(256);
        builder.Property(b => b.PepCheckedAtUtc);
        builder.Property(b => b.PepReviewDueAtUtc);
        builder.Property(b => b.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(b => b.MerchantId);
    }
}

public class ComplianceReviewConfiguration : IEntityTypeConfiguration<ComplianceReview>
{
    public void Configure(EntityTypeBuilder<ComplianceReview> builder)
    {
        builder.ToTable("ComplianceReviews");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.ReviewType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(c => c.Outcome).HasConversion<string>().HasMaxLength(32);
        builder.Property(c => c.Notes).HasMaxLength(2000);

        builder.HasIndex(c => c.MerchantId);
        builder.HasIndex(c => c.ApplicationId);
        builder.HasIndex(c => c.ReviewType);
        builder.HasIndex(c => c.Outcome);
    }
}

public class MerchantLimitConfiguration : IEntityTypeConfiguration<MerchantLimit>
{
    public void Configure(EntityTypeBuilder<MerchantLimit> builder)
    {
        builder.ToTable("MerchantLimits");
        builder.HasKey(l => l.Id);

        builder.Property(l => l.LimitType).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(l => l.Currency).HasMaxLength(3).IsRequired();
        builder.Property(l => l.ApprovedBy);
        builder.Property(l => l.ApprovedAtUtc);
        builder.Property(l => l.OverrideReason).HasMaxLength(500);

        builder.HasIndex(l => l.MerchantId);
        builder.HasIndex(l => l.LimitType);
    }
}

public class MerchantIntegrationConfiguration : IEntityTypeConfiguration<MerchantIntegration>
{
    public void Configure(EntityTypeBuilder<MerchantIntegration> builder)
    {
        builder.ToTable("MerchantIntegrations");
        builder.HasKey(mi => mi.Id);

        builder.Property(mi => mi.DisplayName).HasMaxLength(150).IsRequired();
        builder.Property(mi => mi.IntegrationType).HasMaxLength(64).IsRequired();
        builder.Property(mi => mi.Environment).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(mi => mi.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(mi => mi.WebhookUrl).HasMaxLength(1000);
        builder.Property(mi => mi.WebhookSecret).HasMaxLength(256);
        builder.Property(mi => mi.CallbackSuccessUrl).HasMaxLength(1000);
        builder.Property(mi => mi.CallbackFailureUrl).HasMaxLength(1000);
        builder.Property(mi => mi.CallbackCancelUrl).HasMaxLength(1000);
        builder.Property(mi => mi.IpWhitelist).HasMaxLength(1000);
        builder.Property(mi => mi.MetadataJson).HasColumnType("jsonb");

        builder.HasIndex(mi => mi.MerchantId);
        builder.HasIndex(mi => mi.Status);
        builder.HasIndex(mi => mi.Environment);
    }
}

public class MerchantStatusHistoryConfiguration : IEntityTypeConfiguration<MerchantStatusHistory>
{
    public void Configure(EntityTypeBuilder<MerchantStatusHistory> builder)
    {
        builder.ToTable("MerchantStatusHistories");
        builder.HasKey(h => h.Id);

        builder.Property(h => h.NewStatus).HasMaxLength(32).IsRequired();
        builder.Property(h => h.OldStatus).HasMaxLength(32);
        builder.Property(h => h.Reason).HasMaxLength(500);
        builder.Property(h => h.Notes).HasMaxLength(2000);

        builder.HasIndex(h => h.MerchantId);
        builder.HasIndex(h => h.CreatedAtUtc);

        builder.HasOne(h => h.Merchant)
            .WithMany(m => m.StatusHistory)
            .HasForeignKey(h => h.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MerchantFeeInvoiceConfiguration : IEntityTypeConfiguration<MerchantFeeInvoice>
{
    public void Configure(EntityTypeBuilder<MerchantFeeInvoice> builder)
    {
        builder.ToTable("MerchantFeeInvoices");
        builder.HasKey(i => i.Id);

        builder.Property(i => i.InvoiceNumber).HasMaxLength(100).IsRequired();
        builder.HasIndex(i => i.InvoiceNumber).IsUnique();

        builder.Property(i => i.Currency).HasMaxLength(3).IsRequired();
        builder.Property(i => i.Status).HasMaxLength(32).IsRequired();

        builder.HasIndex(i => i.MerchantId);
        builder.HasIndex(i => i.IssuedAtUtc);

        builder.HasOne(i => i.Merchant)
            .WithMany(m => m.FeeInvoices)
            .HasForeignKey(i => i.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class SettlementAccountConfiguration : IEntityTypeConfiguration<SettlementAccount>
{
    public void Configure(EntityTypeBuilder<SettlementAccount> builder)
    {
        builder.ToTable("SettlementAccounts");
        builder.HasKey(s => s.Id);

        builder.Property(s => s.ProviderCode).HasMaxLength(64).IsRequired();
        builder.Property(s => s.AccountNumber).HasMaxLength(34).IsRequired();
        builder.Property(s => s.AccountHolderName).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Currency).HasMaxLength(3).IsRequired();
        builder.Property(s => s.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        // One designated settlement account per merchant.
        builder.HasIndex(s => s.MerchantId).IsUnique();
        builder.HasIndex(s => s.Status);
        builder.HasIndex(s => s.ProviderCode);

        builder.HasOne(s => s.Merchant)
            .WithMany()
            .HasForeignKey(s => s.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MerchantAuditLogConfiguration : IEntityTypeConfiguration<MerchantAuditLog>
{
    public void Configure(EntityTypeBuilder<MerchantAuditLog> builder)
    {
        builder.ToTable("MerchantAuditLogs");
        builder.HasKey(a => a.Id);

        builder.Property(a => a.ActionType).HasMaxLength(64).IsRequired();
        builder.Property(a => a.FieldName).HasMaxLength(100);
        builder.Property(a => a.OldValue).HasMaxLength(1000);
        builder.Property(a => a.NewValue).HasMaxLength(1000);
        builder.Property(a => a.ActorEmail).HasMaxLength(256);
        builder.Property(a => a.IpAddress).HasMaxLength(64);
        builder.Property(a => a.Reason).HasMaxLength(500);

        builder.HasIndex(a => a.MerchantId);
        builder.HasIndex(a => a.CreatedAtUtc);
        builder.HasIndex(a => a.ActionType);

        builder.HasOne(a => a.Merchant)
            .WithMany()
            .HasForeignKey(a => a.MerchantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}


