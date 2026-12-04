using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AllTech.Admin.Implementation.HttpClients;

/// <summary>
/// Adds the service-to-service <c>X-Internal-Key</c> header to calls Admin makes to owner
/// modules. The key is resolved the same way every module resolves the key it expects:
/// <c>Internal:ApiKey</c>, then <c>AllTech_INTERNAL_API_KEY</c>, then the dev fallback (Development only).
/// </summary>
public sealed class InternalKeyHandler(
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<InternalKeyHandler> logger) : DelegatingHandler
{
    public const string HeaderName = "X-Internal-Key";
    public const string DevFallback = "AllTech-dev-internal-key";

    private static int _warned;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var key = ResolveKey(configuration, environment);
        if (string.IsNullOrWhiteSpace(key))
        {
            if (Interlocked.Exchange(ref _warned, 1) == 0)
                logger.LogWarning("No internal API key configured (Internal:ApiKey / AllTech_INTERNAL_API_KEY); owner calls will be rejected.");
        }
        else
        {
            request.Headers.Remove(HeaderName);
            request.Headers.TryAddWithoutValidation(HeaderName, key);
        }

        return base.SendAsync(request, cancellationToken);
    }

    public static string? ResolveKey(IConfiguration configuration, IHostEnvironment environment)
    {
        var key = configuration["Internal:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            key = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
        if (!string.IsNullOrWhiteSpace(key))
            return key.Trim();
        return environment.IsDevelopment() ? DevFallback : null;
    }
}
