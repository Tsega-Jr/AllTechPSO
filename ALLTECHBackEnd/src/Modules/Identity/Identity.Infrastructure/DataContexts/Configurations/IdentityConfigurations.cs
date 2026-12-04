using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using AllTech.Identity.Infrastructure.Models;

namespace AllTech.Identity.Infrastructure.DataContexts.Configurations;

public class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("Users");
        builder.HasKey(u => u.Id);

        builder.Property(u => u.Phone).HasMaxLength(32).IsRequired();
        builder.Property(u => u.Email).HasMaxLength(320);
        builder.Property(u => u.FullName).HasMaxLength(200).IsRequired();
        builder.Property(u => u.PasswordHash).HasMaxLength(400).IsRequired();
        builder.Property(u => u.PasswordResetTokenHash).HasMaxLength(128);
        builder.Property(u => u.MfaSecretProtected).HasMaxLength(200);
        builder.Property(u => u.MfaPendingSecretProtected).HasMaxLength(200);
        builder.Property(u => u.MfaRecoveryCodeHashes).HasMaxLength(1000);
        builder.Property(u => u.MfaChallengeHash).HasMaxLength(128);
        builder.HasIndex(u => u.MfaChallengeHash);
        builder.Property(u => u.Type).HasConversion<string>().HasMaxLength(32).IsRequired();
        builder.Property(u => u.Status).HasConversion<string>().HasMaxLength(32).IsRequired();

        builder.HasIndex(u => u.Phone).IsUnique();
        // Postgres unique indexes admit multiple NULLs, so the optional email stays unique per set account.
        builder.HasIndex(u => u.Email).IsUnique();
        builder.HasIndex(u => u.Status);
        builder.HasIndex(u => u.Type);

        builder.HasMany(u => u.UserRoles)
            .WithOne(ur => ur.User)
            .HasForeignKey(ur => ur.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("Roles");
        builder.HasKey(r => r.Id);

        builder.Property(r => r.Scope).HasMaxLength(32).IsRequired();
        builder.Property(r => r.Code).HasMaxLength(100).IsRequired();
        builder.Property(r => r.Name).HasMaxLength(100).IsRequired();
        builder.Property(r => r.Description).HasMaxLength(300);

        builder.HasIndex(r => new { r.Scope, r.Code }).IsUnique();

        builder.HasMany(r => r.UserRoles)
            .WithOne(ur => ur.Role)
            .HasForeignKey(ur => ur.RoleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(r => r.RolePermissions)
            .WithOne(rp => rp.Role)
            .HasForeignKey(rp => rp.RoleId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("Permissions");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Code).HasMaxLength(120).IsRequired();
        builder.Property(p => p.Module).HasMaxLength(60).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(300).IsRequired();

        builder.HasIndex(p => p.Code).IsUnique();
        builder.HasIndex(p => p.Module);

        builder.HasMany(p => p.RolePermissions)
            .WithOne(rp => rp.Permission)
            .HasForeignKey(rp => rp.PermissionId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class UserRoleConfiguration : IEntityTypeConfiguration<UserRole>
{
    public void Configure(EntityTypeBuilder<UserRole> builder)
    {
        builder.ToTable("UserRoles");
        builder.HasKey(ur => new { ur.UserId, ur.RoleId });
    }
}

public class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> builder)
    {
        builder.ToTable("RolePermissions");
        builder.HasKey(rp => new { rp.RoleId, rp.PermissionId });
    }
}

public class AuditLogEntryConfiguration : IEntityTypeConfiguration<AuditLogEntry>
{
    public void Configure(EntityTypeBuilder<AuditLogEntry> builder)
    {
        builder.ToTable("AuditLogs");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).UseIdentityAlwaysColumn();

        builder.Property(a => a.Action).HasMaxLength(120).IsRequired();
        builder.Property(a => a.ActorEmail).HasMaxLength(320);
        builder.Property(a => a.ActorType).HasMaxLength(32);
        builder.Property(a => a.ResourceType).HasMaxLength(60);
        builder.Property(a => a.IpAddress).HasMaxLength(64);
        builder.Property(a => a.UserAgent).HasMaxLength(512);
        builder.Property(a => a.CorrelationId).HasMaxLength(64);

        builder.HasIndex(a => new { a.MerchantId, a.CreatedAtUtc });
        builder.HasIndex(a => new { a.ActorId, a.CreatedAtUtc });
        builder.HasIndex(a => new { a.ResourceType, a.ResourceId });
        builder.HasIndex(a => a.CreatedAtUtc);
    }
}