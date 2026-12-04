using AllTech.Admin.Implementation.Approvals.DTOs;
using AllTech.Admin.Implementation.HttpClients;

namespace AllTech.Admin.Api.Security;

/// <summary>The caller's roles and permissions for the current request, and where they came from.</summary>
public sealed record CallerAccess(
    IdentityAccessStatus Status,
    IReadOnlyCollection<string> Roles,
    IReadOnlyCollection<string> Permissions,
    bool IsLive,
    string? ErrorCode = null,
    string? ErrorMessage = null)
{
    public CallerContext ToCallerContext() => new(Roles, Permissions);
}

public interface ICallerAccessResolver
{
    Task<CallerAccess> ResolveAsync(CancellationToken ct = default);
}

/// <summary>
/// Reads (GET/HEAD/OPTIONS) use the roles and permissions in the caller's token. Writes ask
/// Identity for the caller's current access, once per request, so a revoked permission or a
/// suspended account stops working immediately instead of when the token expires.
/// </summary>
public sealed class CallerAccessResolver(
    IHttpContextAccessor httpContextAccessor,
    IIdentityAccessClient identity) : ICallerAccessResolver
{
    private Task<CallerAccess>? _resolved;

    public Task<CallerAccess> ResolveAsync(CancellationToken ct = default)
        => _resolved ??= ResolveCoreAsync(ct);

    public static bool IsSafeMethod(string method) =>
        HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method);

    private async Task<CallerAccess> ResolveCoreAsync(CancellationToken ct)
    {
        var http = httpContextAccessor.HttpContext
            ?? throw new InvalidOperationException("Caller access can only be resolved inside an HTTP request.");

        var user = http.User;
        var fromToken = user.ToCaller();
        var authorization = http.Request.Headers.Authorization.ToString();

        if (user.Identity?.IsAuthenticated != true || IsSafeMethod(http.Request.Method) || string.IsNullOrWhiteSpace(authorization))
            return new CallerAccess(IdentityAccessStatus.Ok, fromToken.Roles, fromToken.Permissions, IsLive: false);

        var live = await identity.GetCurrentAccessAsync(authorization, ct);
        return new CallerAccess(live.Status, live.Roles, live.Permissions, IsLive: true, live.ErrorCode, live.ErrorMessage);
    }
}
