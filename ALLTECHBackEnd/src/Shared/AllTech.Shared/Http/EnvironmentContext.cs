using Microsoft.AspNetCore.Http;
using AllTech.Shared.Enums;

namespace AllTech.Shared.Http;

public class EnvironmentContext(IHttpContextAccessor httpContextAccessor) : IEnvironmentContext
{
    public const string HeaderName = "X-Environment";

    public bool IsSandbox
    {
        get
        {
            var httpContext = httpContextAccessor.HttpContext;
            if (httpContext is null)
            {
                return false;
            }

            // 1. Highest Priority: Explicit API key prefix (sk_test_... vs sk_live_...)
            // Prevents fraud where an external caller attempts to pass a test key with a Live header or vice-versa.
            var apiKey = Security.ApiKeySecurity.ExtractKeyFromRequest(httpContext.Request);
            if (!string.IsNullOrEmpty(apiKey) &&
                Security.ApiKeySecurity.TryDetermineEnvironment(apiKey, out var isApiKeySandbox))
            {
                return isApiKeySandbox;
            }

            // 2. Portal / Session Context: Authenticated merchant UI passes X-Environment header
            var header = httpContext.Request.Headers[HeaderName].ToString();
            if (!string.IsNullOrWhiteSpace(header))
            {
                return string.Equals(header, "Sandbox", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header, "Test", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(header, "Development", StringComparison.OrdinalIgnoreCase);
            }

            // 3. Fallback: Query parameter (?env=sandbox or ?mode=test)
            var query = httpContext.Request.Query["env"].ToString();
            if (string.IsNullOrWhiteSpace(query))
            {
                query = httpContext.Request.Query["mode"].ToString();
            }

            return string.Equals(query, "sandbox", StringComparison.OrdinalIgnoreCase)
                || string.Equals(query, "test", StringComparison.OrdinalIgnoreCase);
        }
    }

    public AppEnvironment Current => IsSandbox ? AppEnvironment.Development : AppEnvironment.Production;
}
