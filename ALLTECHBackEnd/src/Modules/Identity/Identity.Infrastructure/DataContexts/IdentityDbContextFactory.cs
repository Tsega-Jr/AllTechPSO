using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AllTech.Identity.Infrastructure.DataContexts;

/// <summary>
/// Used by the EF Core design-time tools (dotnet ef migrations ...).
/// Pass a connection string as the first argument or set the AllTech_CONNECTION env variable.
/// </summary>
public class IdentityDbContextFactory : IDesignTimeDbContextFactory<IdentityDbContext>
{
    public IdentityDbContext CreateDbContext(string[] args)
    {
        var connectionString = args.FirstOrDefault()
            ?? Environment.GetEnvironmentVariable("AllTech_CONNECTION")
            // Local development database only (README, docker-compose). Never put a shared or
            // remote server here: pass --connection or set AllTech_CONNECTION instead.
            ??"Host=localhost;Port=5432;Database=alltechpayment;Username=postgres;Password=P@ssw0rd";
        var options = new DbContextOptionsBuilder<IdentityDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__AllTechMigrations", "identity"))
            .Options;

        return new IdentityDbContext(options);
    }
}