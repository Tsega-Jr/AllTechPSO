using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.HttpClients;

public interface IAdminApiClient
{
    Task<IReadOnlyList<AdminDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(
        Guid id,
        CancellationToken ct = default);

    Task<IReadOnlyList<AdminDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(
        Guid id,
        string? bearerToken,
        CancellationToken ct = default);

    Task<IReadOnlyList<AdminDocumentRequirementDto>> GetDocumentTypesAsync(
        string? module = "merchant",
        CancellationToken ct = default);

    Task<IReadOnlyList<AdminSystemSettingDto>> GetSystemSettingsAsync(
        string? module = null,
        CancellationToken ct = default);

    Task<IReadOnlyList<AdminSystemSettingDto>> GetSystemSettingsAsync(
        string? module,
        string? bearerToken,
        CancellationToken ct = default);

    Task<AdminSystemSettingDto?> GetSystemSettingAsync(
        string key,
        CancellationToken ct = default);

    Task<AdminSystemSettingDto?> GetSystemSettingAsync(
        string key,
        string? bearerToken,
        CancellationToken ct = default);
}

public sealed record AdminSystemSettingDto(
    string Key,
    string Value,
    string? Description = null,
    string? Module = null,
    bool IsSensitive = false,
    DateTime? UpdatedAtUtc = null,
    Guid? UpdatedBy = null);

public sealed record AdminDocumentRequirementDto(
    string Code,
    string Name,
    string? Description,
    IReadOnlyList<string>? AllowedExtensions,
    IReadOnlyList<string>? AllowedMimeTypes,
    long MaxFileSizeBytes,
    bool IsRequired,
    bool IsActive);

public class AdminApiClient(
    HttpClient httpClient,
    ILogger<AdminApiClient> logger,
    IHttpContextAccessor? httpContextAccessor = null) : IAdminApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters =
        {
            new JsonStringEnumConverter(),
            new FlexibleStringConverter()
        }
    };

    public async Task<IReadOnlyList<AdminDocumentRequirementDto>> GetDocumentTypesAsync(
        string? module = "merchant",
        CancellationToken ct = default)
    {
        try
        {
            var query = string.IsNullOrWhiteSpace(module) ? "" : $"?module={Uri.EscapeDataString(module)}&activeOnly=true";
            var result = await GetAsync<IReadOnlyList<AdminDocumentRequirementDto>>(
                $"internal/v1/document-types{query}",
                bearerToken: null,
                ct);
            return result ?? [];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve document types from internal Admin endpoint.");
            return [];
        }
    }

    public Task<IReadOnlyList<AdminSystemSettingDto>> GetSystemSettingsAsync(
        string? module = null,
        CancellationToken ct = default)
    {
        return GetSystemSettingsAsync(module, bearerToken: null, ct);
    }

    public async Task<IReadOnlyList<AdminSystemSettingDto>> GetSystemSettingsAsync(
        string? module,
        string? bearerToken,
        CancellationToken ct = default)
    {
        try
        {
            var query = string.IsNullOrWhiteSpace(module) ? "" : $"?module={Uri.EscapeDataString(module)}";
            var result = await GetAsync<IReadOnlyList<AdminSystemSettingDto>>(
                $"api/v1/system-settings{query}",
                bearerToken,
                ct);
            return result ?? [];
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve system settings from Admin API api/v1/system-settings; trying internal endpoint fallback.");
            try
            {
                var query = string.IsNullOrWhiteSpace(module) ? "" : $"?module={Uri.EscapeDataString(module)}";
                var fallback = await GetAsync<IReadOnlyList<AdminSystemSettingDto>>(
                    $"internal/v1/system-config{query}",
                    bearerToken,
                    ct);
                return fallback ?? [];
            }
            catch (Exception fallbackEx)
            {
                logger.LogWarning(fallbackEx, "Failed to retrieve system settings from internal endpoint fallback.");
                return [];
            }
        }
    }

    public Task<AdminSystemSettingDto?> GetSystemSettingAsync(
        string key,
        CancellationToken ct = default)
    {
        return GetSystemSettingAsync(key, bearerToken: null, ct);
    }

    public async Task<AdminSystemSettingDto?> GetSystemSettingAsync(
        string key,
        string? bearerToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        var escapedKey = Uri.EscapeDataString(key.Trim());
        try
        {
            return await GetAsync<AdminSystemSettingDto>(
                $"api/v1/system-settings/{escapedKey}",
                bearerToken,
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve system setting '{Key}' from Admin API api/v1/system-settings; trying internal endpoint fallback.", key);
            try
            {
                return await GetAsync<AdminSystemSettingDto>(
                    $"internal/v1/system-config/{escapedKey}",
                    bearerToken,
                    ct);
            }
            catch (Exception fallbackEx)
            {
                logger.LogWarning(fallbackEx, "Failed to retrieve system setting '{Key}' from internal endpoint fallback.", key);
                return null;
            }
        }
    }

    public Task<IReadOnlyList<AdminDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(
        Guid id,
        CancellationToken ct = default)
    {
        return GetMerchantDocumentRequirementsAsync(id, bearerToken: null, ct);
    }

    public async Task<IReadOnlyList<AdminDocumentRequirementDto>> GetMerchantDocumentRequirementsAsync(
        Guid id,
        string? bearerToken,
        CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<IReadOnlyList<AdminDocumentRequirementDto>>(
                $"api/v1/merchants/{id}/document-requirements",
                bearerToken,
                ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to retrieve merchant document requirements for {MerchantId} from Admin; falling back to catalog.", id);
            return await GetDocumentTypesAsync("merchant", ct);
        }
    }

    /// <summary>
    /// Reusable HTTP GET method for Admin service endpoints.
    /// </summary>
    public async Task<TResponse> GetAsync<TResponse>(
        string endpoint,
        string? bearerToken = null,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(
            () => new HttpRequestMessage(HttpMethod.Get, endpoint),
            bearerToken,
            ct);
    }

    /// <summary>
    /// Reusable HTTP POST method for Admin service endpoints.
    /// </summary>
    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint,
        TRequest request,
        string? bearerToken = null,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(
            () => new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            },
            bearerToken,
            ct);
    }

    /// <summary>
    /// Reusable HTTP PUT method for Admin service endpoints.
    /// </summary>
    public async Task<TResponse> PutAsync<TRequest, TResponse>(
        string endpoint,
        TRequest request,
        string? bearerToken = null,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(
            () => new HttpRequestMessage(HttpMethod.Put, endpoint)
            {
                Content = JsonContent.Create(request, options: JsonOptions)
            },
            bearerToken,
            ct);
    }

    /// <summary>
    /// Reusable HTTP DELETE method for Admin service endpoints.
    /// </summary>
    public async Task<TResponse> DeleteAsync<TResponse>(
        string endpoint,
        string? bearerToken = null,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(
            () => new HttpRequestMessage(HttpMethod.Delete, endpoint),
            bearerToken,
            ct);
    }

    private async Task<TResponse> SendAsync<TResponse>(
        Func<HttpRequestMessage> requestFactory,
        string? bearerToken,
        CancellationToken ct)
    {
        using var request = requestFactory();

        if (!string.IsNullOrWhiteSpace(bearerToken))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }
        else if (httpContextAccessor?.HttpContext?.Request.Headers.TryGetValue("Authorization", out var authHeader) == true &&
                 !string.IsNullOrWhiteSpace(authHeader))
        {
            request.Headers.TryAddWithoutValidation("Authorization", authHeader.ToString());
        }

        if (!request.Headers.Contains("X-Internal-Key"))
        {
            var internalKey = httpContextAccessor?.HttpContext?.Request.Headers.TryGetValue("X-Internal-Key", out var ikHeader) == true && !string.IsNullOrWhiteSpace(ikHeader)
                ? ikHeader.ToString()
                : "AllTech-dev-internal-key";
            request.Headers.TryAddWithoutValidation("X-Internal-Key", internalKey);
        }

        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, ct);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Failed to reach Admin service at {BaseAddress}", httpClient.BaseAddress);
            throw new DomainException(503, "admin.unavailable", "Admin service is currently unreachable. Please ensure Admin.Api (port 7093) is running.");
        }

        var contentString = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            throw HandleErrorResponse(response.StatusCode, contentString);
        }

        return UnwrapAndDeserialize<TResponse>(contentString);
    }

    private DomainException HandleErrorResponse(System.Net.HttpStatusCode statusCode, string content)
    {
        logger.LogWarning("Admin service call failed with status {StatusCode}: {Body}", statusCode, content);

        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            string? code = root.TryGetProperty("code", out var c) ? c.GetString() : null;
            string? detail = root.TryGetProperty("detail", out var d)
                ? d.GetString()
                : root.TryGetProperty("title", out var t) ? t.GetString() : null;

            // Also check ApiResponse<T> error envelope { error: { code, message } }
            if (string.IsNullOrWhiteSpace(detail) && root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                if (err.TryGetProperty("code", out var ec)) code = ec.GetString();
                if (err.TryGetProperty("message", out var em)) detail = em.GetString();
            }

            if (!string.IsNullOrWhiteSpace(detail))
            {
                return new DomainException((int)statusCode, code ?? "admin.error", detail);
            }
        }
        catch (JsonException)
        {
        }

        return new DomainException((int)statusCode, "admin.error", $"Admin service call failed ({statusCode}).");
    }

    private TResponse UnwrapAndDeserialize<TResponse>(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return default!;
        }

        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            if (root.TryGetProperty("data", out var d))
            {
                if (d.ValueKind == JsonValueKind.Null)
                {
                    return default!;
                }
                var result = JsonSerializer.Deserialize<TResponse>(d.GetRawText(), JsonOptions);
                return result!;
            }

            var fallbackResult = JsonSerializer.Deserialize<TResponse>(root.GetRawText(), JsonOptions);
            if (fallbackResult is null)
            {
                throw new DomainException(500, "admin.invalid_response", $"Admin service returned empty payload for {typeof(TResponse).Name}.");
            }
            return fallbackResult;
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Failed to parse Admin service response: {Body}", content);
            throw new DomainException(500, "admin.invalid_response", $"Failed to parse response from Admin service: {ex.Message}");
        }
    }
}
