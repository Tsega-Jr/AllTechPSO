using System.Security.Claims;

namespace AllTech.Shared.Authorization;

/// <summary>
/// Resolves the caller's effective permission codes from the permission authority.
/// Modules that own role/permission state (the Identity module) implement this so
/// grants and revocations apply on the next request instead of waiting for a new
/// token. When no provider is registered, [RequiresPermission] falls back to the
/// permission claims minted into the access token at login.
/// </summary>
public interface ICurrentPermissionProvider
{
    Task<IReadOnlySet<string>> GetPermissionsAsync(ClaimsPrincipal principal, CancellationToken ct = default);
}