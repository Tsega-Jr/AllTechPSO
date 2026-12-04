using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;

namespace AllTech.Payments.Infrastructure.DataContexts;

/// <summary>
/// Used by the EF Core design-time tools (dotnet ef migrations ...).
/// Reads connection string from args, AllTech_CONNECTION / ConnectionStrings__AllTechPostgres env vars,
/// or appsettings files from Payment.Api.
/// </summary>
public class PaymentDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
{
    public PaymentDbContext CreateDbContext(string[] args)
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
                Path.Combine(current, "..", "Payment.Api"),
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

        connectionString ??= "Host=localhost;Port=5432;Database=alltechpayment;Username=AllTech;Password=AllTech_dev_pw";

        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__AllTechMigrations", "payment"))
            .ConfigureWarnings(w => w.Ignore(RelationalEventId.PendingModelChangesWarning))
            .Options;

        return new PaymentDbContext(options);
    }
}