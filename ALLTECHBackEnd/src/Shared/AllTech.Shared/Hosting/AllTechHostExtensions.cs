using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using AllTech.Shared.Authorization;
using AllTech.Shared.Exceptions;
using AllTech.Shared.Health;
using AllTech.Shared.Http;
using AllTech.Shared.Middlewares;
using AllTech.Shared.Options;

namespace AllTech.Shared.Hosting;

/// <summary>
/// Shared host defaults for each module API: JWT authentication, permission
/// authorization, security middlewares, Swagger, health, CORS and the standard
/// ApiResponse pipeline. Modules add only their own services.
/// </summary>
public static class AllTechHostExtensions
{
    public static WebApplicationBuilder AddAllTechApiDefaults(this WebApplicationBuilder builder, string serviceId)
    {
        var config = builder.Configuration;

        var jwt = config.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
        var security = config.GetSection("Security").Get<SecurityOptions>() ?? new SecurityOptions();
        security.AllowedOrigins = config.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        security.AllowedHosts = config["AllowedHosts"]?.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];

        builder.Services.AddSingleton(jwt);
        builder.Services.AddSingleton(security);

        // Fail fast in any non-development environment instead of running with a
        // weak signing key or an open CORS allow-list.
        if (!builder.Environment.IsDevelopment())
        {
            if (string.IsNullOrWhiteSpace(jwt.TokenSecret) ||
                jwt.TokenSecret.Length < 32 ||
                jwt.TokenSecret.Contains("REPLACE-ME", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Jwt:TokenSecret must be a unique secret of at least 32 characters outside Development.");
            }

            if (security.AllowedOrigins.Length == 0)
            {
                throw new InvalidOperationException(
                    "Cors:AllowedOrigins must be an explicit allow-list outside Development.");
            }
        }

        builder.Services.Configure<JwtOptions>(config.GetSection("Jwt"));
        builder.Services.Configure<SecurityOptions>(opts =>
        {
            opts.MaxLoginAttempts = security.MaxLoginAttempts;
            opts.LockoutMinutes = security.LockoutMinutes;
            opts.ResetTokenTtlMinutes = security.ResetTokenTtlMinutes;
            opts.PublicBaseUrl = security.PublicBaseUrl;
            opts.MerchantPublicBaseUrl = security.MerchantPublicBaseUrl;
            opts.EnforceOriginValidation = security.EnforceOriginValidation;
            opts.AllowedOrigins = security.AllowedOrigins;
            opts.AllowedHosts = security.AllowedHosts;
        });

        builder.Services
            .AddControllers(options =>
            {
                var policy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
                options.Filters.Add(new AuthorizeFilter(policy));
            })
            .AddJsonOptions(options =>
            {
                // Accept string enum names (e.g. "Staff", "Active") from clients
                // instead of requiring integer values.
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
            });

        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = $"AllTech {serviceId} API", Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header
            });
            options.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                {
                    new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
                    Array.Empty<string>()
                }
            });
        });

        builder.Services.AddProblemDetails();
        builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
        builder.Services.AddSingleton<IHealthService, HealthService>();
        builder.Services.AddHealthChecks();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<IEnvironmentContext, EnvironmentContext>();

        // Per-IP throttling. Global limiter protects every endpoint; the
        // 'AllTech-sensitive' policy applies to credential-handling endpoints.
        builder.Services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            limiter.OnRejected = static async (context, ct) =>
            {
                context.HttpContext.Response.ContentType = "application/problem+json; charset=utf-8";
                await context.HttpContext.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc6585",
                    title = "Too many requests. Please slow down and retry later.",
                    status = StatusCodes.Status429TooManyRequests,
                    traceId = context.HttpContext.TraceIdentifier
                }, ct);
            };

            limiter.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(static ctx =>
                RateLimitPartition.GetFixedWindowLimiter(PartitionKey(ctx), static _ => new FixedWindowRateLimiterOptions
                {
                    AutoReplenishment = true,
                    PermitLimit = 300,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));

            limiter.AddPolicy("AllTech-sensitive", static ctx =>
                RateLimitPartition.GetFixedWindowLimiter(PartitionKey(ctx), static _ => new FixedWindowRateLimiterOptions
                {
                    AutoReplenishment = true,
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        });

        builder.Services.AddCors(options =>
        {
            options.AddPolicy("AllTech-cors", policy =>
            {
                if (builder.Environment.IsDevelopment())
                {
                    policy.SetIsOriginAllowed(origin =>
                    {
                        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback)
                        {
                            return true;
                        }
                        return (security.AllowedOrigins ?? []).Any(o => string.Equals(o.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));
                    });
                }
                else if (security.AllowedOrigins is { Length: > 0 })
                {
                    policy.WithOrigins(security.AllowedOrigins);
                }
                else
                {
                    policy.AllowAnyOrigin();
                }
                policy.AllowAnyMethod().AllowAnyHeader();
            });
        });

        // Sign-out ends a token on the server: each API asks Identity about the token's jti.
        var identityUrl = Environment.GetEnvironmentVariable("AllTech_IDENTITY_URL") ?? "http://localhost:7091";
        builder.Services.AddMemoryCache();
        builder.Services.AddHttpClient<AllTech.Shared.Security.ISessionRevocationChecker, AllTech.Shared.Security.SessionRevocationChecker>(client =>
        {
            client.BaseAddress = new Uri(identityUrl.TrimEnd('/') + "/");
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        builder.Services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.SaveToken = true;
                options.Events = AllTech.Shared.Security.SessionRevocationChecker.BearerEvents();
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    ValidIssuer = jwt.Issuer,
                    ValidAudience = jwt.Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.TokenSecret)),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
            });

        builder.Services.AddAuthorization();

        return builder;
    }

    public static WebApplication UseAllTechApiDefaults(this WebApplication app)
    {
        var security = app.Services.GetRequiredService<SecurityOptions>();

        var env = app.Environment;
        if (!env.IsDevelopment())
        {
            app.UseHsts();
        }

        // Outermost first: exception normalization, then security headers, then
        // CORS + rate limiting, then the host/origin guards, then auth.
        app.UseExceptionHandler();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseCors("AllTech-cors");
        app.UseRateLimiter();
        app.UseMiddleware<HostGuardMiddleware>(security);
        app.UseMiddleware<OriginValidationMiddleware>(security, env);
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseSwagger();
        app.UseSwaggerUI();
        app.MapControllers();
        app.MapHealthChecks("/health");

        app.Lifetime.ApplicationStopping.Register(() => app.Logger.LogInformation("{Service} stopping", app.Environment.ApplicationName));

        return app;
    }

    private static string PartitionKey(HttpContext context)
        => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}