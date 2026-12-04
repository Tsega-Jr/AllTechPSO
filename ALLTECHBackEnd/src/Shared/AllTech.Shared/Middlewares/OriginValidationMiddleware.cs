using System.Text.Json;
using AllTech.Shared.Options;

namespace AllTech.Shared.Middlewares;

/// <summary>
/// CSRF / cross-site defense layer. Authentication uses bearer tokens (not
/// cookies), but this middleware additionally rejects state-changing requests
/// that carry an Origin header outside the configured allow-list.
/// </summary>
public class OriginValidationMiddleware(RequestDelegate next, SecurityOptions options, IHostEnvironment? env = null)
{
    private static readonly HashSet<string> SafeMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        HttpMethods.Get, HttpMethods.Head, HttpMethods.Options, HttpMethods.Trace
    };

    public async Task InvokeAsync(HttpContext context)
    {
        var isStateChanging = !SafeMethods.Contains(context.Request.Method);
        var origin = context.Request.Headers.Origin.ToString();

        if (options.EnforceOriginValidation && isStateChanging && !string.IsNullOrWhiteSpace(origin))
        {
            // Same-origin check: Requests from Swagger UI or host itself (same scheme + host:port) are safe
            var requestOrigin = $"{context.Request.Scheme}://{context.Request.Host.Value}";
            if (string.Equals(origin.TrimEnd('/'), requestOrigin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase))
            {
                await next(context);
                return;
            }

            var allowed = options.AllowedOrigins ?? [];
            var originAllowed = allowed.Any(o => string.Equals(o.TrimEnd('/'), origin.TrimEnd('/'), StringComparison.OrdinalIgnoreCase));

            // In development, also accept localhost/loopback origins from frontend dev servers
            if (!originAllowed && env is not null && env.IsDevelopment() && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback)
            {
                originAllowed = true;
            }

            if (!originAllowed)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json; charset=utf-8";
                await context.Response.WriteAsJsonAsync(new
                {
                    type = "https://tools.ietf.org/html/rfc7807",
                    title = "Cross-origin request rejected.",
                    status = StatusCodes.Status403Forbidden,
                    traceId = context.TraceIdentifier
                }, JsonSerializerOptions.Default);
                return;
            }
        }

        await next(context);
    }
}