using Microsoft.EntityFrameworkCore;
using AllTech.Payments.Implementation;
using AllTech.Payments.Implementation.Providers.MockProvider;
using AllTech.Payments.Implementation.Providers.Telebirr;
using AllTech.Payments.Implementation.Services.Settlement;
using AllTech.Payments.Infrastructure;
using AllTech.Payments.Infrastructure.DataContexts;
using AllTech.Shared.Constants;
using AllTech.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddAllTechApiDefaults("Payment");

var connectionString = builder.Configuration.GetConnectionString(ConnectionStrings.AllTechPostgres)
    ?? throw new InvalidOperationException("Connection string 'AllTechPostgres' is missing.");

builder.Services.AddPaymentInfrastructure(connectionString);
builder.Services.AddPaymentImplementation();
builder.Services.Configure<MockProviderOptions>(builder.Configuration.GetSection("MockProvider"));
builder.Services.Configure<TelebirrOptions>(builder.Configuration.GetSection("Telebirr"));

// Background jobs
builder.Services.AddHostedService<NightlySettlementJob>();

builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres");

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PaymentDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("PaymentMigration");
    try
    {
        logger.LogInformation("Applying pending migrations for PaymentDbContext...");
        db.Database.Migrate();
        logger.LogInformation("Payment migrations applied successfully.");
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Failed to apply migrations automatically. Checking connection...");
    }
}

app.UseAllTechApiDefaults();
app.Run();

public partial class Program;
