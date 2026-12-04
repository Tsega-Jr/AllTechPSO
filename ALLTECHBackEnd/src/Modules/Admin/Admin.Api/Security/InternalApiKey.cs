using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.ApiResponse;

namespace AllTech.Admin.Api.Security;

internal static class InternalApiKey
{
    public const string HeaderName = "X-Internal-Key";
    public const string DevFallback = "AllTech-dev-internal-key";

    public static IActionResult? RejectIfUnauthorized(
        HttpRequest request,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var expected = ResolveExpectedKey(configuration, environment);
        if (string.IsNullOrWhiteSpace(expected))
        {
            return new ObjectResult(ApiResponse<object>.Fail(
                    "internal_key.not_configured",
                    "Internal API key is not configured."))
                { StatusCode = StatusCodes.Status503ServiceUnavailable };
        }

        if (!request.Headers.TryGetValue(HeaderName, out var provided) ||
            !FixedEquals(provided.ToString(), expected))
        {
            return new UnauthorizedObjectResult(ApiResponse<object>.Fail(
                "internal_key.invalid",
                "Missing or invalid internal API key."));
        }

        return null;
    }

    public static string? ResolveExpectedKey(IConfiguration configuration, IHostEnvironment environment)
    {
        var key = configuration["Internal:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            key = Environment.GetEnvironmentVariable("AllTech_INTERNAL_API_KEY");
        if (!string.IsNullOrWhiteSpace(key))
            return key.Trim();
        return environment.IsDevelopment() ? DevFallback : null;
    }

    private static bool FixedEquals(string provided, string expected)
    {
        var providedBytes = Encoding.UTF8.GetBytes(provided);
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        if (providedBytes.Length != expectedBytes.Length)
            return false;
        return CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }
}
