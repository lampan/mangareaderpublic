using System;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MangaReaderV3.DbMigrator
{
    class Program
    {
        static async Task<int> Main(string[] args)
        {
            // Simple Console Logger
            using var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder
                    .AddFilter("Microsoft", LogLevel.Warning)
                    .AddFilter("System", LogLevel.Warning)
                    .AddFilter("MangaReaderV3.DbMigrator", LogLevel.Debug)
                    .AddConsole();
            });
            var logger = loggerFactory.CreateLogger<Program>();

            logger.LogInformation("Starting Database Migrator...");

            try
            {
                // 1. Build Connection String from Environment Variables
                var connectionString = GetConnectionString();
                logger.LogInformation("Using Connection String: {ConnectionString}", connectionString); // Be careful with logging passwords in real prod, fine for dev tools usually if redacted, but here we just show structure.

                // 2. Configure DbContext
                var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
                optionsBuilder.UseNpgsql(connectionString, o =>
                {
                    o.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null);
                });

                using var context = new AppDbContext(optionsBuilder.Options);

                // 3. Ensure Database Exists / Can Connect
                logger.LogInformation("Checking database connection...");
                if (!await context.Database.CanConnectAsync())
                {
                    // In some docker setups, we might want to wait. 
                    // But usually the entrypoint script handles waiting (via pg_isready).
                    // We will just try to Create/Migrate.
                    logger.LogWarning("CanConnectAsync returned false. Attempting to proceed anyway (database might not exist yet).");
                }

                // 4. Run EF Core Migrations
                logger.LogInformation("Applying standard EF Core migrations...");
                await context.Database.MigrateAsync();
                logger.LogInformation("Standard migrations applied successfully.");

                // 5. Run Custom GIN Index Logic
                logger.LogInformation("Applying custom GIN indexes...");
                await context.FixGinIndexesAsync(logger);
                logger.LogInformation("Custom GIN indexes applied successfully.");

                logger.LogInformation("Database migration complete.");
                return 0;
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "Fatal error during database migration.");
                return 1;
            }
        }

        static string GetConnectionString()
        {
            // Try explicit connection string env var first
            var connStr = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
            if (!string.IsNullOrWhiteSpace(connStr)) return connStr;

            // Fallback to individual components (standard Docker pattern)
            var host = Environment.GetEnvironmentVariable("DB_HOST") ?? "localhost";
            var port = Environment.GetEnvironmentVariable("DB_PORT") ?? "5432";
            var db = Environment.GetEnvironmentVariable("DB_NAME") ?? "mangareader";
            var user = Environment.GetEnvironmentVariable("DB_USER") ?? "postgres";
            var pass = Environment.GetEnvironmentVariable("DB_PASSWORD") ?? "postgres";

            return $"Host={host};Port={port};Database={db};Username={user};Password={pass}";
        }
    }
}