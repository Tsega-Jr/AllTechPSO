using System.Diagnostics;

namespace AllTech.Shared.Middlewares;

/// <summary>
/// Emits the baseline response security headers and suppresses server
/// fingerprinting headers (Server / X-Powered-By).
/// </summary>
public class SecurityHeadersMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var response = context.Response;
        response.Headers.Remove("Server");
        response.Headers.Remove("X-Powered-By");

        response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
        response.Headers.TryAdd("X-Frame-Options", "DENY");
        response.Headers.TryAdd("Referrer-Policy", "no-referrer");
        response.Headers.TryAdd("X-Permitted-Cross-Domain-Policies", "none");
        response.Headers.TryAdd("Cross-Origin-Resource-Policy", "same-origin");
        response.Headers.TryAdd("Cross-Origin-Opener-Policy", "same-origin");
        response.Headers.TryAdd("Permissions-Policy", "camera=(), microphone=(), geolocation=(), interest-cohort=()");
        if (context.Request.Path.StartsWithSegments("/swagger"))
        {
            response.Headers.TryAdd(
                "Content-Security-Policy",
                "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self'; connect-src 'self'; media-src 'self'; object-src 'none'; base-uri 'self'; frame-ancestors 'none'");
        }
        else
        {
            response.Headers.TryAdd(
                "Content-Security-Policy",
                "default-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'");
        }

        // HSTS is only advertised over HTTPS and outside Development.
        if (context.Request.IsHttps &&
            !context.RequestServices.GetRequiredService<IHostEnvironment>().IsDevelopment())
        {
            response.Headers.TryAdd("Strict-Transport-Security", "max-age=31536000; includeSubDomains");
        }

        return next(context);
    }
}