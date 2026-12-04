using System.IdentityModel.Tokens.Jwt;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using AllTech.Shared.ApiResponse;

namespace AllTech.Shared.Security;

/// <summary>Asks Identity whether an access token was ended by sign-out.</summary>
public interface ISessionRevocationChecker
{
    Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default);
}

/// <summary>
/// Calls Identity's internal endpoint and caches each answer briefly. A token ended by sign-out
/// can still pass for up to <see cref="CacheDuration"/>; a failed check fails closed (401).
/// </summary>
public sealed class SessionRevocationChecker(HttpClient http, IMemoryCache cache, ILogger<SessionRevocationChecker> logger)
    : ISessionRevocationChecker
{
    public static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public sealed record SessionStatus(bool Revoked);

    public async Task<bool> IsRevokedAsync(string jti, CancellationToken ct = default)
    {
        var cacheKey = "session_revoked_" + jti;
        if (cache.TryGetValue(cacheKey, out bool cached))
        {
            return cached;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"internal/v1/sessions/{Uri.EscapeDataString(jti)}/revoked");
        var key = Environment.GetEnvironmentVariable(InternalApiKey.EnvironmentVariable);
        request.Headers.Add(InternalApiKey.HeaderName,
            string.IsNullOrWhiteSpace(key) ? InternalApiKey.DevFallback : key.Trim());

        using var response = await http.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Session check returned {Status}; failing closed", (int)response.StatusCode);
            throw new HttpRequestException($"Session check returned {(int)response.StatusCode}.");
        }

        var wrapper = await response.Content.ReadFromJsonAsync<ApiResponse<SessionStatus>>(JsonOptions, ct);
        if (wrapper?.Data is null)
        {
            throw new HttpRequestException("Session check returned no status.");
        }

        cache.Set(cacheKey, wrapper.Data.Revoked, CacheDuration);
        return wrapper.Data.Revoked;
    }

    /// <summary>Wires the check into JWT validation for every API.</summary>
    public static JwtBearerEvents BearerEvents() => new()
    {
        OnTokenValidated = async context =>
        {
            // Tokens issued before jti existed have no id to check; they expire on their own.
            var jti = context.Principal?.FindFirst(JwtRegisteredClaimNames.Jti)?.Value;
            if (string.IsNullOrWhiteSpace(jti))
            {
                return;
            }

            try
            {
                var checker = context.HttpContext.RequestServices.GetRequiredService<ISessionRevocationChecker>();
                if (await checker.IsRevokedAsync(jti, context.HttpContext.RequestAborted))
                {
                    context.Fail("session_revoked");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                context.Fail("session_check_unavailable");
            }
        }
    };
}
