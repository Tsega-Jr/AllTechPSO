using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Admin.Infrastructure.DataContexts;
using AllTech.Shared.Constants;

namespace AllTech.Admin.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAdminInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AdminDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__AllTechMigrations", "admin");
                npgsql.EnableRetryOnFailure(3);
                npgsql.ConfigureDataSource(ds => ds.EnableDynamicJson());
            }));

        return services;
    }
}