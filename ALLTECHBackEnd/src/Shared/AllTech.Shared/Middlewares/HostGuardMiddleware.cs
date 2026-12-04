using AllTech.Shared.Options;

namespace AllTech.Shared.Middlewares;

/// <summary>
/// Host-header validation. Prevents DNS-rebinding and host-header injection by
/// only serving requests whose Host header is in the configured allow-list
/// (wildcards are honored by matching the leading segment).
/// </summary>
public class HostGuardMiddleware(RequestDelegate next, SecurityOptions options)
{
    public async Task InvokeAsync(HttpContext context)
    {
        var allowed = options.AllowedHosts;
        var host = context.Request.Host.Host;

        if (allowed is { Length: > 0 } &&
            !allowed.Contains("*", StringComparer.Ordinal) &&
            !string.IsNullOrWhiteSpace(host) &&
            !AnyAllowed(allowed, host))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        await next(context);
    }

    private static bool AnyAllowed(string[] allowed, string host)
        => allowed.Any(pattern =>
        {
            var p = pattern.Trim();
            if (p.Equals(host, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (p.StartsWith("*.", StringComparison.Ordinal))
            {
                return host.EndsWith(p[1..], StringComparison.OrdinalIgnoreCase);
            }

            return false;
        });
}