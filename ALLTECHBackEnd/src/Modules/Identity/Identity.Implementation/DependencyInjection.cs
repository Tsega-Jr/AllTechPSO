using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AllTech.Identity.Implementation.Interfaces;
using AllTech.Identity.Implementation.Notifications.Interfaces;
using AllTech.Identity.Implementation.Notifications.Services;
using AllTech.Identity.Implementation.Services;
using AllTech.Shared.Authorization;

namespace AllTech.Identity.Implementation;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityImplementation(this IServiceCollection services)
    {
        services.AddScoped<IPasswordHasher, PasswordHasher>();
        services.AddScoped<IAuditService, AuditService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IMfaService, MfaService>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IUserService, UserService>();
        services.AddScoped<IRoleService, RoleService>();
        services.AddScoped<IPermissionService, PermissionService>();

        // Dynamic permission enforcement: DB-backed, immediate-effect snapshot lookup.
        services.AddMemoryCache();
        services.AddSingleton<PermissionCacheState>();
        services.AddScoped<PermissionCache>();
        services.AddScoped<IPermissionCache>(sp => sp.GetRequiredService<PermissionCache>());
        services.AddScoped<ICurrentPermissionProvider>(sp => sp.GetRequiredService<PermissionCache>());

        services.AddSingleton<ILoginThrottleService, LoginThrottleService>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();

        return services;
    }
}