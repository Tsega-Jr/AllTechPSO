using AllTech.Merchants.Implementation;
using AllTech.Merchants.Infrastructure;
using AllTech.Shared.Constants;
using AllTech.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddAllTechApiDefaults("Merchant");

var connectionString = builder.Configuration.GetConnectionString(ConnectionStrings.AllTechPostgres)
    ?? throw new InvalidOperationException("Connection string 'AllTechPostgres' is missing.");

builder.Services.AddMerchantInfrastructure(connectionString);
builder.Services.AddMerchantImplementation();

builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres");

var app = builder.Build();

app.UseAllTechApiDefaults();
app.Run();

public partial class Program;