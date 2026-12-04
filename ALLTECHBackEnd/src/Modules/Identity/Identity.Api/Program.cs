using Microsoft.EntityFrameworkCore;
using AllTech.Identity.Implementation;
using AllTech.Identity.Api.Authorization;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Options;
using AllTech.Identity.Implementation.Services;
using AllTech.Identity.Infrastructure;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Shared.Constants;
using AllTech.Shared.Hosting;

var builder = WebApplication.CreateBuilder(args);

builder.AddAllTechApiDefaults("Identity");

var connectionString = builder.Configuration.GetConnectionString(ConnectionStrings.AllTechPostgres)
    ?? throw new InvalidOperationException("Connection string 'AllTechPostgres' is missing.");

builder.Services.AddIdentityInfrastructure(connectionString);
builder.Services.AddIdentityImplementation();

// Token issuance lives in the Identity API layer next to the JWT packages.
builder.Services.AddScoped<ITokenService, TokenService>();

// Identity bootstrap options (default Super Admin account).
var identitySeedOptions = builder.Configuration.GetSection("Identity").Get<IdentitySeedOptions>() ?? new IdentitySeedOptions();
if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(identitySeedOptions.BootstrapAdminPassword) ||
     identitySeedOptions.BootstrapAdminPassword == IdentitySeedOptions.DevBootstrapPasswordPlaceholder))
{
    throw new InvalidOperationException(
        "Identity:BootstrapAdminPassword must be replaced from its default outside Development.");
}
builder.Services.AddSingleton(identitySeedOptions);

// Two-factor authentication: TOTP secrets are encrypted at rest with a dedicated key.
var mfaOptions = builder.Configuration.GetSection(MfaOptions.SectionName).Get<MfaOptions>() ?? new MfaOptions();
byte[] mfaKey;
var mfaKeyDerived = false;
if (!string.IsNullOrWhiteSpace(mfaOptions.EncryptionKey))
{
    mfaKey = Convert.FromBase64String(mfaOptions.EncryptionKey);
    if (mfaKey.Length != 32)
    {
        throw new InvalidOperationException("Security:Mfa:EncryptionKey must be base64 of exactly 32 random bytes.");
    }
}
else if (builder.Environment.IsProduction())
{
    throw new InvalidOperationException(
        "Security:Mfa:EncryptionKey (base64, 32 bytes) is required in Production to encrypt authenticator secrets.");
}
else
{
    var jwtSecret = builder.Configuration["Jwt:TokenSecret"] ?? string.Empty;
    mfaKey = MfaSecretProtector.DeriveKey(jwtSecret);
    mfaKeyDerived = true;
}
builder.Services.AddSingleton(mfaOptions);
builder.Services.AddSingleton(new MfaSecretProtector(mfaKey));

// Health checks (readiness probe includes PostgreSQL).
builder.Services.AddHealthChecks().AddNpgSql(connectionString, name: "postgres");

var app = builder.Build();

if (mfaKeyDerived)
{
    app.Logger.LogWarning(
        "Security:Mfa:EncryptionKey is not set; authenticator secrets are encrypted with a key derived from Jwt:TokenSecret. " +
        "Set a dedicated key before production: rotating the JWT secret would otherwise invalidate every enrolled authenticator.");
}

// Idempotent identity bootstrap; skipped cleanly when PostgreSQL is not reachable yet.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
    var seedOptions = scope.ServiceProvider.GetRequiredService<IdentitySeedOptions>();
    var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("IdentitySeed");
    try
    {
        await IdentitySeeder.SeedAsync(db, hasher, seedOptions, app.Environment.IsDevelopment());
        logger.LogInformation("Identity seed completed.");
    }
    catch (Exception ex)
    {
        logger.LogWarning(ex, "Identity seed skipped (database unavailable?).");
    }
}

app.UseAllTechApiDefaults();
app.Run();

public partial class Program;