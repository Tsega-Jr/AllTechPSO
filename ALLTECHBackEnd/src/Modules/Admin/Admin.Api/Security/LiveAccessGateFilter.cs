using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using AllTech.Admin.Implementation.HttpClients;
using AllTech.Shared.ApiResponse;

namespace AllTech.Admin.Api.Security;

/// <summary>
/// Global filter that checks the caller's live access before any [RequiresPermission] runs on a
/// write request. It turns "Identity unreachable" into a 503 and "account no longer allowed"
/// into a 403 with Identity's reason; the Shared permission filter would report both as a
/// generic 403.
/// </summary>
public sealed class LiveAccessGateFilter(ICallerAccessResolver resolver) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        if (http.User.Identity?.IsAuthenticated != true || CallerAccessResolver.IsSafeMethod(http.Request.Method))
            return;

        var access = await resolver.ResolveAsync(http.RequestAborted);

        switch (access.Status)
        {
            case IdentityAccessStatus.Unavailable:
                context.Result = new ObjectResult(ApiResponse<object>.Fail(
                    "identity.unavailable",
                    "Your permissions could not be verified right now. Try again shortly."))
                {
                    StatusCode = StatusCodes.Status503ServiceUnavailable
                };
                break;

            case IdentityAccessStatus.Denied:
                context.Result = new ObjectResult(ApiResponse<object>.Fail(
                    access.ErrorCode ?? "auth.access_revoked",
                    access.ErrorMessage ?? "Your access has changed. Sign in again to continue."))
                {
                    StatusCode = StatusCodes.Status403Forbidden
                };
                break;
        }
    }
}
