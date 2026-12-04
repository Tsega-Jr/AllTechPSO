using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using AllTech.Shared.Audit;
using AllTech.Shared.Exceptions;

namespace AllTech.Merchants.Implementation.HttpClients;

public interface IIdentityApiClient
{
    Task<IdentityUserResultDto> RegisterMerchantUserAsync(
        string phone,
        string? email,
        string fullName,
        string password,
        string? role = null,
        CancellationToken ct = default);

    Task UpdateMerchantUserRoleAsync(Guid userId, string role, CancellationToken ct = default);

    Task<IReadOnlyList<IdentityRoleDto>> GetRolesAsync(CancellationToken ct = default);

    Task AssignUserRolesAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct = default);
}

public record IdentityRoleDto(
    Guid Id,
    string Name,
    string? Description,
    bool IsSystem);

public record IdentityUserResultDto(
    Guid Id,
    string Phone,
    string? Email,
    string FullName,
    string Status = "Active");

public class IdentityApiClient(HttpClient httpClient, ILogger<IdentityApiClient> logger) : IIdentityApiClient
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

    public async Task<IdentityUserResultDto> RegisterMerchantUserAsync(
        string phone,
        string? email,
        string fullName,
        string password,
        string? role = null,
        CancellationToken ct = default)
    {
        var payload = new { phone, email, fullName, password, role };
        return await PostAsync<object, IdentityUserResultDto>("api/v1/auth/register-merchant", payload, ct);
    }

    public async Task UpdateMerchantUserRoleAsync(Guid userId, string role, CancellationToken ct = default)
    {
        var payload = new { role };
        await PutAsync<object, object>($"api/v1/auth/merchant-user/{userId}/role", payload, ct);
    }

    public async Task<IReadOnlyList<IdentityRoleDto>> GetRolesAsync(CancellationToken ct = default)
    {
        return await GetAsync<IReadOnlyList<IdentityRoleDto>>("api/v1/roles", ct);
    }

    public async Task AssignUserRolesAsync(Guid userId, IReadOnlyList<Guid> roleIds, CancellationToken ct = default)
    {
        await PutAsync<object, object>($"api/v1/users/{userId}/roles", new { roleIds }, ct);
    }

    /// <summary>
    /// Reusable HTTP POST method for Identity service endpoints.
    /// </summary>
    public async Task<TResponse> PostAsync<TRequest, TResponse>(
        string endpoint,
        TRequest request,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.PostAsJsonAsync(endpoint, request, JsonOptions, ct), ct);
    }

    /// <summary>
    /// Reusable HTTP GET method for Identity service endpoints.
    /// </summary>
    public async Task<TResponse> GetAsync<TResponse>(
        string endpoint,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.GetAsync(endpoint, ct), ct);
    }

    /// <summary>
    /// Reusable HTTP PUT method for Identity service endpoints.
    /// </summary>
    public async Task<TResponse> PutAsync<TRequest, TResponse>(
        string endpoint,
        TRequest request,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.PutAsJsonAsync(endpoint, request, JsonOptions, ct), ct);
    }

    /// <summary>
    /// Reusable HTTP DELETE method for Identity service endpoints.
    /// </summary>
    public async Task<TResponse> DeleteAsync<TResponse>(
        string endpoint,
        CancellationToken ct = default)
    {
        return await SendAsync<TResponse>(() => httpClient.DeleteAsync(endpoint, ct), ct);
    }

    private async Task<TResponse> SendAsync<TResponse>(
        Func<Task<HttpResponseMessage>> sendRequest,
        CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await sendRequest();
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Failed to reach Identity service at {BaseAddress}", httpClient.BaseAddress);
            throw new DomainException(503, "identity.unavailable", "Identity service is currently unreachable. Please ensure Identity.Api (port 7091) is running.");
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
        var safeBody = AuditMaskingHelper.MaskJson(content) ?? "[masked]";
        logger.LogWarning("Identity service call failed with status {StatusCode}: {Body}", statusCode, safeBody);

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
                return new DomainException((int)statusCode, code ?? "identity.error", detail);
            }
        }
        catch (JsonException)
        {
            // Fall through for non-JSON payloads
        }

        return new DomainException((int)statusCode, "identity.error", $"Identity service call failed ({statusCode}).");
    }

    private TResponse UnwrapAndDeserialize<TResponse>(string content)
    {
        try
        {
            using var doc = JsonDocument.Parse(content);
            var root = doc.RootElement;
            // Handle ApiResponse envelope { success: true, data: { ... } } or direct response shape
            var target = root.TryGetProperty("data", out var d) && d.ValueKind != JsonValueKind.Null ? d : root;

            var result = JsonSerializer.Deserialize<TResponse>(target.GetRawText(), JsonOptions);
            if (result is null)
            {
                throw new DomainException(500, "identity.invalid_response", $"Identity service returned empty payload for {typeof(TResponse).Name}.");
            }
            return result;
        }
        catch (Exception ex) when (ex is not DomainException)
        {
            logger.LogError(ex, "Failed to parse Identity service response: {Body}", content);
            throw new DomainException(500, "identity.invalid_response", $"Failed to parse response from Identity service: {ex.Message}");
        }
    }
}

/// <summary>
/// Converter that safely reads strings, numbers, booleans, or null into C# string properties.
/// Avoids JsonException when an API serializes enum values as numbers (e.g. 1 instead of "Active").
/// </summary>
public class FlexibleStringConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Number => reader.TryGetInt64(out var l) ? l.ToString() : reader.GetDouble().ToString(),
            JsonTokenType.True => "true",
            JsonTokenType.False => "false",
            JsonTokenType.Null => null,
            _ => reader.GetString()
        };
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value);
    }
}
