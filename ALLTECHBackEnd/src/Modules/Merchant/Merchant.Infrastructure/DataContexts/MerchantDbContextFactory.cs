using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace AllTech.Merchants.Infrastructure.DataContexts;

/// <summary>
/// Used by the EF Core design-time tools (dotnet ef migrations ...).
/// Reads connection string from args, AllTech_CONNECTION / ConnectionStrings__AllTechPostgres env vars,
/// or appsettings files from Merchant.Api.
/// </summary>
public class MerchantDbContextFactory : IDesignTimeDbContextFactory<MerchantDbContext>
{
    public MerchantDbContext CreateDbContext(string[] args)
    {
        var connectionString = args.FirstOrDefault()
            ?? Environment.GetEnvironmentVariable("AllTech_CONNECTION")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__AllTechPostgres");

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            var current = Directory.GetCurrentDirectory();
            var candidates = new[]
            {
                current,
                Path.Combine(current, "..", "Merchant.Api"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory)
            };

            foreach (var dir in candidates)
            {
                if (Directory.Exists(dir) &&
                    (File.Exists(Path.Combine(dir, "appsettings.Development.json")) ||
                     File.Exists(Path.Combine(dir, "appsettings.json"))))
                {
                    var config = new ConfigurationBuilder()
                        .SetBasePath(Path.GetFullPath(dir))
                        .AddJsonFile("appsettings.json", optional: true)
                        .AddJsonFile("appsettings.Development.json", optional: true)
                        .Build();

                    connectionString = config.GetConnectionString("AllTechPostgres");
                    if (!string.IsNullOrWhiteSpace(connectionString))
                    {
                        break;
                    }
                }
            }
        }
        // Local development database only (README, docker-compose). Never put a shared or
        // remote server here: pass --connection or set AllTech_CONNECTION instead.

        connectionString ??= "Host=localhost;Port=5432;Database=alltechpayment;Username=postgres;Password=P@ssw0rd";

        var options = new DbContextOptionsBuilder<MerchantDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__AllTechMigrations", "merchant"))
            .Options;

        return new MerchantDbContext(options);
    }
}