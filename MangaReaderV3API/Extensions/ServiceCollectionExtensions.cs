using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using MangaReaderAPI.Services;

namespace MangaReaderV3API.Extensions
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddRepositories(this IServiceCollection services)
        {
            services.AddScoped(typeof(IDatabaseQuery<>), typeof(DatabaseQuery<>));
            services.AddScoped<IMangaRepository, MangaRepository>();
            // Add other repositories as needed

            return services;
        }

        public static IServiceCollection AddCaching(this IServiceCollection services, IConfiguration configuration)
        {
            // Register distributed cache
            services.AddDistributedMemoryCache();

            // Register cache service
            services.AddScoped<ICacheService, CacheService>();

            return services;
        }

        public static IServiceCollection AddDatabase(this IServiceCollection services, IConfiguration configuration)
        {
            // Register database context factory
            services.AddPooledDbContextFactory<AppDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection"),
                    npgsqlOptions => npgsqlOptions.EnableRetryOnFailure())
                .EnableDetailedErrors()
                .EnableSensitiveDataLogging());

            return services;
        }

        /// <summary>
        /// Adds database migration services to the service collection
        /// </summary>
        public static IServiceCollection AddDatabaseMigrations(this IServiceCollection services)
        {
            // Register the database initializer service
            services.AddScoped<IDatabaseInitializer, DatabaseInitializer>();

            return services;
        }
    }
}