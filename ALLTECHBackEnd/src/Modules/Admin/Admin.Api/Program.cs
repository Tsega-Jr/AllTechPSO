using Microsoft.EntityFrameworkCore;
using AllTech.Admin.Api.Security;
using AllTech.Admin.Implementation;
using AllTech.Admin.Infrastructure;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Shared.Constants;
using AllTech.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddAllTechApiDefaults("Admin");

var connectionString = builder.Configuration.GetConnectionString(ConnectionStrings.AllTechPostgres)
    ?? throw new InvalidOperationException("Connection string 'AllTechPostgres' is missing.");

builder.Services.AddAdminInfrastructure(connectionString);
builder.Services.AddAdminImplementation(builder.Configuration);
builder.Services.AddAdminLiveAccess();

builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres");

var app = builder.Build();

app.UseAllTechApiDefaults();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
    await db.Database.MigrateAsync();
    await AdminSeeder.SeedAsync(db);
}

app.Run();

public partial class Program;
