using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace AllTech.Admin.Infrastructure.DataContexts;

/// <summary>
/// Used by the EF Core design-time tools (dotnet ef migrations ...).
/// Pass a connection string as the first argument or set the AllTech_CONNECTION env variable.
/// </summary>
public class AdminDbContextFactory : IDesignTimeDbContextFactory<AdminDbContext>
{
    public AdminDbContext CreateDbContext(string[] args)
    {
        var connectionString = args.FirstOrDefault()
            ?? Environment.GetEnvironmentVariable("AllTech_CONNECTION")
            // Locazl development database only (README, docker-compose). Never put a shared or
            // remote server here: pass --connection or set AllTech_CONNECTION instead.
            ?? "Host=localhost;Port=5432;Database=alltechpayment;Username=postgres;Password=P@ssw0rd";

        var options = new DbContextOptionsBuilder<AdminDbContext>() 
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__AllTechMigrations", "admin");
                npgsql.ConfigureDataSource(ds => ds.EnableDynamicJson());
            })
            .Options;

        return new AdminDbContext(options);
    }
}