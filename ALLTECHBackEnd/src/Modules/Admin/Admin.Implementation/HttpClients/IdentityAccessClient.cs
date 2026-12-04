using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace AllTech.Admin.Implementation.HttpClients;

public enum IdentityAccessStatus
{
    Ok,
    Denied,
    Unavailable
}

/// <summary>The caller's current roles and permissions as Identity reports them.</summary>
public sealed record IdentityAccessResult(
    IdentityAccessStatus Status,
    IReadOnlyList<string> Roles,
    IReadOnlyList<string> Permissions,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public static IdentityAccessResult Ok(IReadOnlyList<string> roles, IReadOnlyList<string> permissions)
        => new(IdentityAccessStatus.Ok, roles, permissions);

    public static IdentityAccessResult Denied(string? code, string? message)
        => new(IdentityAccessStatus.Denied, [], [], code, message);

    public static IdentityAccessResult Unavailable()
        => new(IdentityAccessStatus.Unavailable, [], []);
}

/// <summary>Result of a directory read from Identity; <see cref="Data"/> is set only when Status is Ok.</summary>
public sealed record IdentityRead<T>(
    IdentityAccessStatus Status,
    T? Data,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public bool IsOk => Status == IdentityAccessStatus.Ok && Data is not null;

    public IdentityRead<TOther> As<TOther>() => new(Status, default, ErrorCode, ErrorMessage);
}

public sealed record IdentityPermission(Guid Id, string Code);

public sealed record IdentityRole(Guid Id, string Name, IReadOnlyList<Guid> PermissionIds);

/// <summary>Only the user's ID and role IDs; no names or contact details are kept.</summary>
public sealed record IdentityUser(Guid Id, IReadOnlyList<Guid> RoleIds);

public interface IIdentityAccessClient
{
    /// <summary>
    /// Reads the caller's live roles and permissions from Identity's <c>GET api/v1/auth/me</c>,
    /// authenticated with the caller's own bearer token.
    /// </summary>
    Task<IdentityAccessResult> GetCurrentAccessAsync(string authorizationHeader, CancellationToken ct = default);

    /// <summary>Identity's permission catalog. Needs <c>permissions.view</c>.</summary>
    Task<IdentityRead<IReadOnlyList<IdentityPermission>>> GetPermissionsAsync(string authorizationHeader, CancellationToken ct = default);

    /// <summary>All roles with their permission IDs. Needs <c>roles.view</c>.</summary>
    Task<IdentityRead<IReadOnlyList<IdentityRole>>> GetRolesAsync(string authorizationHeader, CancellationToken ct = default);

    /// <summary>Active users holding the role, with all their role IDs. Needs <c>users.view</c>.</summary>
    Task<IdentityRead<IReadOnlyList<IdentityUser>>> GetActiveUsersInRoleAsync(Guid roleId, string authorizationHeader, CancellationToken ct = default);
}

/// <summary>
/// Calls Identity with the caller's own bearer token. <c>/auth/me</c> is read-only in Identity,
/// but its response also carries a newly issued access token; only <c>data.roles</c> and
/// <c>data.permissions</c> are read, and response bodies are never logged.
/// </summary>
public sealed class IdentityAccessClient(HttpClient http, ILogger<IdentityAccessClient> logger) : IIdentityAccessClient
{
    private const string MePath = "api/v1/auth/me";
    private const string PermissionsPath = "api/v1/permissions";
    private const string RolesPath = "api/v1/roles";
    private const string UsersPath = "api/v1/users";

    private const int UserPageSize = 100;
    private const int MaxUserPages = 20;

    public async Task<IdentityAccessResult> GetCurrentAccessAsync(string authorizationHeader, CancellationToken ct = default)
    {
        var read = await GetDataAsync(MePath, authorizationHeader, ct);
        return read.Status switch
        {
            IdentityAccessStatus.Ok when read.Data.ValueKind == JsonValueKind.Object
                => IdentityAccessResult.Ok(ReadStrings(read.Data, "roles"), ReadStrings(read.Data, "permissions")),
            IdentityAccessStatus.Denied => IdentityAccessResult.Denied(read.ErrorCode, read.ErrorMessage),
            _ => IdentityAccessResult.Unavailable()
        };
    }

    public async Task<IdentityRead<IReadOnlyList<IdentityPermission>>> GetPermissionsAsync(string authorizationHeader, CancellationToken ct = default)
    {
        var read = await GetDataAsync(PermissionsPath, authorizationHeader, ct);
        if (read.Status != IdentityAccessStatus.Ok) return read.As<IReadOnlyList<IdentityPermission>>();
        if (read.Data.ValueKind != JsonValueKind.Array) return Malformed<IReadOnlyList<IdentityPermission>>(PermissionsPath);

        var list = new List<IdentityPermission>();
        foreach (var item in read.Data.EnumerateArray())
        {
            if (TryGetGuid(item, "id", out var id) && TryGetString(item, "code", out var code))
                list.Add(new IdentityPermission(id, code));
        }
        return Ok<IReadOnlyList<IdentityPermission>>(list);
    }

    public async Task<IdentityRead<IReadOnlyList<IdentityRole>>> GetRolesAsync(string authorizationHeader, CancellationToken ct = default)
    {
        var read = await GetDataAsync(RolesPath, authorizationHeader, ct);
        if (read.Status != IdentityAccessStatus.Ok) return read.As<IReadOnlyList<IdentityRole>>();
        if (read.Data.ValueKind != JsonValueKind.Array) return Malformed<IReadOnlyList<IdentityRole>>(RolesPath);

        var list = new List<IdentityRole>();
        foreach (var item in read.Data.EnumerateArray())
        {
            if (TryGetGuid(item, "id", out var id))
            {
                var name = TryGetString(item, "name", out var n) ? n : id.ToString();
                list.Add(new IdentityRole(id, name, ReadGuids(item, "permissionIds")));
            }
        }
        return Ok<IReadOnlyList<IdentityRole>>(list);
    }

    public async Task<IdentityRead<IReadOnlyList<IdentityUser>>> GetActiveUsersInRoleAsync(
        Guid roleId, string authorizationHeader, CancellationToken ct = default)
    {
        var users = new Dictionary<Guid, IdentityUser>();
        for (var page = 1; page <= MaxUserPages; page++)
        {
            var path = $"{UsersPath}?roleId={roleId}&status=active&page={page}&pageSize={UserPageSize}";
            var read = await GetDataAsync(path, authorizationHeader, ct);
            if (read.Status != IdentityAccessStatus.Ok) return read.As<IReadOnlyList<IdentityUser>>();

            if (!TryGetProperty(read.Data, "items", out var items) || items.ValueKind != JsonValueKind.Array)
                return Malformed<IReadOnlyList<IdentityUser>>(UsersPath);

            foreach (var item in items.EnumerateArray())
            {
                if (TryGetGuid(item, "id", out var id))
                    users[id] = new IdentityUser(id, ReadGuids(item, "roleIds"));
            }

            var totalPages = TryGetProperty(read.Data, "totalPages", out var tp) && tp.TryGetInt32(out var t) ? t : 1;
            if (page >= totalPages) break;
        }
        return Ok<IReadOnlyList<IdentityUser>>(users.Values.ToList());
    }

    /// <summary>GETs <paramref name="path"/> and returns the envelope's <c>data</c> element (cloned).</summary>
    private async Task<IdentityRead<JsonElement>> GetDataAsync(string path, string authorizationHeader, CancellationToken ct)
    {
        if (!AuthenticationHeaderValue.TryParse(authorizationHeader, out var auth))
            return new(IdentityAccessStatus.Denied, default, "auth.unauthorized", "The request has no valid bearer token.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = auth;

            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                var (code, message) = await ReadErrorAsync(response, ct);
                logger.LogInformation("Identity refused {Path} with {StatusCode} ({ErrorCode}).",
                    StripQuery(path), (int)response.StatusCode, code ?? "none");
                return new(IdentityAccessStatus.Denied, default, code, message);
            }

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Identity call {Path} failed with {StatusCode}.", StripQuery(path), (int)response.StatusCode);
                return new(IdentityAccessStatus.Unavailable, default);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!TryGetProperty(doc.RootElement, "data", out var data))
            {
                logger.LogWarning("Identity call {Path} returned an unexpected body shape.", StripQuery(path));
                return new(IdentityAccessStatus.Unavailable, default);
            }

            return new(IdentityAccessStatus.Ok, data.Clone());
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning("Identity call {Path} could not be completed: {ErrorType}.", StripQuery(path), ex.GetType().Name);
            return new(IdentityAccessStatus.Unavailable, default);
        }
    }

    private IdentityRead<T> Malformed<T>(string path)
    {
        logger.LogWarning("Identity call {Path} returned an unexpected body shape.", path);
        return new(IdentityAccessStatus.Unavailable, default);
    }

    private static IdentityRead<T> Ok<T>(T data) => new(IdentityAccessStatus.Ok, data);

    private static string StripQuery(string path)
    {
        var q = path.IndexOf('?');
        return q < 0 ? path : path[..q];
    }

    private static async Task<(string? Code, string? Message)> ReadErrorAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
            if (TryGetProperty(doc.RootElement, "error", out var error) && error.ValueKind == JsonValueKind.Object)
            {
                var code = TryGetString(error, "code", out var c) ? c : null;
                var message = TryGetString(error, "message", out var m) ? m : null;
                return (code, message);
            }
        }
        catch (JsonException)
        {
            // 401 from the JWT handler has no body; fall through.
        }
        return (null, null);
    }

    private static IReadOnlyList<string> ReadStrings(JsonElement parent, string name)
    {
        if (!TryGetProperty(parent, name, out var array) || array.ValueKind != JsonValueKind.Array)
            return [];

        return array.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<Guid> ReadGuids(JsonElement parent, string name)
    {
        if (!TryGetProperty(parent, name, out var array) || array.ValueKind != JsonValueKind.Array)
            return [];

        var list = new List<Guid>();
        foreach (var e in array.EnumerateArray())
        {
            if (e.ValueKind == JsonValueKind.String && e.TryGetGuid(out var g))
                list.Add(g);
        }
        return list;
    }

    private static bool TryGetGuid(JsonElement element, string name, out Guid value)
    {
        value = Guid.Empty;
        return TryGetProperty(element, name, out var v) && v.ValueKind == JsonValueKind.String && v.TryGetGuid(out value);
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!TryGetProperty(element, name, out var v) || v.ValueKind != JsonValueKind.String) return false;
        value = v.GetString() ?? string.Empty;
        return value.Length > 0;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }
}
