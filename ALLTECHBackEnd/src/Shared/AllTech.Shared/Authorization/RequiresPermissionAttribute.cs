using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Shared.ApiResponse;

namespace AllTech.Shared.Authorization;

/// <summary>
/// Role-agnostic, permission-based authorization. Guards controller actions by
/// requiring the caller to hold at least one of the named permissions.
///
/// The check is dynamic: when an <see cref="ICurrentPermissionProvider"/> is
/// registered (the Identity module), the caller's current permissions are resolved
/// on every request so grants/revocations apply immediately without re-login.
/// Otherwise it falls back to the permission claims minted into the access token.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequiresPermissionAttribute : Attribute, IAsyncAuthorizationFilter
{
    public IReadOnlyList<string> Permissions { get; }

    public string Permission => Permissions.Count > 0 ? Permissions[0] : string.Empty;

    public RequiresPermissionAttribute(string permission)
    {
        Permissions = [permission];
    }

    public RequiresPermissionAttribute(params string[] permissions)
    {
        Permissions = permissions;
    }

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        // Policy requires this account to enrol in MFA first; nothing guarded is reachable until then.
        if (user.HasClaim(PermissionClaimHelper.MfaSetupRequiredClaim, "true"))
        {
            context.Result = new ObjectResult(
                ApiResponse<object>.Fail("auth.mfa_enrollment_required", "Set up two-factor authentication to continue."))
            {
                StatusCode = StatusCodes.Status403Forbidden
            };
            return;
        }

        var provider = context.HttpContext.RequestServices.GetService<ICurrentPermissionProvider>();
        if (provider is not null)
        {
            await AuthorizeFromProviderAsync(context, provider, user);
            return;
        }

        AuthorizeFromClaims(context, Permissions);
    }

    private async Task AuthorizeFromProviderAsync(
        AuthorizationFilterContext context,
        ICurrentPermissionProvider provider,
        ClaimsPrincipal user)
    {
        IReadOnlySet<string> current;
        try
        {
            current = await provider.GetPermissionsAsync(user, context.HttpContext.RequestAborted);
        }
        catch
        {
            // Fail closed: a broken permission authority must never widen access.
            Deny(context);
            return;
        }

        if (!Permissions.Any(p => current.Contains(p)))
        {
            Deny(context);
        }
    }

    private static void AuthorizeFromClaims(AuthorizationFilterContext context, IReadOnlyList<string> permissions)
    {
        var hasPermission = context.HttpContext.User
            .FindAll(PermissionClaimHelper.ClaimType)
            .Any(c => permissions.Any(p => c.Value.Equals(p, StringComparison.OrdinalIgnoreCase)));

        if (!hasPermission)
        {
            Deny(context);
        }
    }

    private static void Deny(AuthorizationFilterContext context)
    {
        context.Result = new ObjectResult(
            ApiResponse<object>.Fail("forbidden", "You do not have permission to perform this action."))
        {
            StatusCode = StatusCodes.Status403Forbidden
        };
    }
}

public static class PermissionClaimHelper
{
    public const string ClaimType = "permission";

    /// <summary>Present ("true") on tokens of accounts that must enrol in MFA before using guarded endpoints.</summary>
    public const string MfaSetupRequiredClaim = "mfa_setup_required";
}