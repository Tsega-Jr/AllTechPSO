using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AllTech.Merchants.Infrastructure.DataContexts;
using AllTech.Shared.Constants;

namespace AllTech.Merchants.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddMerchantInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<MerchantDbContext>(options =>
            options.UseNpgsql(connectionString, npgsql =>
            {
                npgsql.MigrationsHistoryTable("__AllTechMigrations", "merchant");
                npgsql.EnableRetryOnFailure(3);
            }));

        services.AddSingleton<AllTech.Merchants.Infrastructure.Storage.IFileStorageService, AllTech.Merchants.Infrastructure.Storage.LocalFileStorageService>();

        return services;
    }
}