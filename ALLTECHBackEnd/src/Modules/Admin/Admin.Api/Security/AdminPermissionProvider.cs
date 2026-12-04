using System.Security.Claims;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Shared.Authorization;

namespace AllTech.Admin.Api.Security;

/// <summary>
/// Supplies [RequiresPermission] with the same per-request access the approval engine sees:
/// token claims for reads, Identity's live permissions for writes.
/// </summary>
public sealed class AdminPermissionProvider(ICallerAccessResolver resolver) : ICurrentPermissionProvider
{
    public async Task<IReadOnlySet<string>> GetPermissionsAsync(ClaimsPrincipal principal, CancellationToken ct = default)
    {
        var access = await resolver.ResolveAsync(ct);

        return access.Status switch
        {
            IdentityAccessStatus.Ok => new HashSet<string>(access.Permissions, StringComparer.OrdinalIgnoreCase),
            IdentityAccessStatus.Denied => new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            // The Shared filter treats an exception as a denial (fail closed).
            _ => throw new InvalidOperationException("Identity could not be reached to verify the caller's permissions.")
        };
    }
}
