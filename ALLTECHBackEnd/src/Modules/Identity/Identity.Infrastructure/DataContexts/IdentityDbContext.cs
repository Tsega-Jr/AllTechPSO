using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Infrastructure.Models;

namespace AllTech.Identity.Infrastructure.DataContexts;

public class IdentityDbContext(DbContextOptions<IdentityDbContext> options) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Role> Roles => Set<Role>();
    public DbSet<Permission> Permissions => Set<Permission>();
    public DbSet<UserRole> UserRoles => Set<UserRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();
    public DbSet<RevokedSession> RevokedSessions => Set<RevokedSession>();
    public DbSet<AuditLogEntry> AuditLogs => Set<AuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<RevokedSession>(e =>
        {
            e.HasKey(r => r.Jti);
            e.HasIndex(r => r.ExpiresAtUtc);
        });

        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("identity");

        modelBuilder.Entity<Organization>(e =>
        {
            e.HasIndex(o => o.Status);
            e.Property(o => o.Metadata).HasColumnType("jsonb");
        });

        modelBuilder.Entity<AuditLogEntry>(e =>
        {
            e.HasKey(a => a.Id);
            e.Property(a => a.Id).UseIdentityAlwaysColumn();
            e.HasIndex(a => new { a.MerchantId, a.CreatedAtUtc });
            e.HasIndex(a => new { a.ActorId, a.CreatedAtUtc });
            e.HasIndex(a => new { a.ResourceType, a.ResourceId });
        });

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(IdentityDbContext).Assembly);
    }
}