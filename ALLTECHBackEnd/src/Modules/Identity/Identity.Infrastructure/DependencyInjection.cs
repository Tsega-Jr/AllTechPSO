using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Identity.Infrastructure.DataContexts;
using AllTech.Shared.Constants;

namespace AllTech.Identity.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<IdentityDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__AllTechMigrations", "identity");
                npgsql.EnableRetryOnFailure(3);
            }));

        return services;
    }
}