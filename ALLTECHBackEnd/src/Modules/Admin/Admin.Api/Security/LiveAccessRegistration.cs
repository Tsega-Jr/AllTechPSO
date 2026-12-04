using Microsoft.AspNetCore.Mvc;
using AllTech.Shared.Authorization;

namespace AllTech.Admin.Api.Security;

public static class LiveAccessRegistration
{
    /// <summary>
    /// Live permission checks for write requests. Requires <c>AddAdminImplementation</c>, which
    /// registers the Identity access client.
    /// </summary>
    public static IServiceCollection AddAdminLiveAccess(this IServiceCollection services)
    {
        services.AddScoped<ICallerAccessResolver, CallerAccessResolver>();
        services.AddScoped<ICurrentPermissionProvider, AdminPermissionProvider>();
        services.AddScoped<LiveAccessGateFilter>();
        services.Configure<MvcOptions>(options => options.Filters.AddService<LiveAccessGateFilter>());
        return services;
    }
}
