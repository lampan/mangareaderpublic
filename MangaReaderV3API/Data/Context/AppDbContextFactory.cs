using System.IO;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace MangaReaderAPI.Data.Context
{
    /// <summary>
    /// Design-time factory for creating AppDbContext instances
    /// This is used by EF Core tools like migrations
    /// </summary>
    public class AppDbContextFactory : IDesignTimeDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext(string[] args)
        {
            // Build configuration
            var configuration = new ConfigurationBuilder()
                .SetBasePath(Directory.GetCurrentDirectory())
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .AddJsonFile($"appsettings.{Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT") ?? "Development"}.json", optional: true)
                .AddEnvironmentVariables() // This allows overriding connection string in Docker
                .Build();

            // Get connection string
            var connectionString = configuration.GetConnectionString("DefaultConnection");

            // Check if we're in a Docker environment and use environment variables if needed
            if (string.IsNullOrEmpty(connectionString) && IsRunningInContainer())
            {
                // Build connection string from environment variables
                var dbHost = Environment.GetEnvironmentVariable("DB_HOST") ?? "localhost";
                var dbPort = Environment.GetEnvironmentVariable("DB_PORT") ?? "5432";
                var dbName = Environment.GetEnvironmentVariable("DB_NAME") ?? "mangareader";
                var dbUser = Environment.GetEnvironmentVariable("DB_USER") ?? "postgres";
                var dbPassword = Environment.GetEnvironmentVariable("DB_PASSWORD") ?? "postgres";

                connectionString = $"Host={dbHost};Port={dbPort};Database={dbName};Username={dbUser};Password={dbPassword}";
            }

            if (string.IsNullOrEmpty(connectionString))
            {
                throw new InvalidOperationException("Database connection string is not configured. " +
                    "Please specify a valid connection string in appsettings.json or environment variables.");
            }

            // Create DbContext options
            var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
            optionsBuilder.UseNpgsql(
                connectionString,
                npgsqlOptions => npgsqlOptions.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(30),
                    errorCodesToAdd: null));

            return new AppDbContext(optionsBuilder.Options);
        }

        /// <summary>
        /// Checks if the application is running in a Docker container
        /// </summary>
        private static bool IsRunningInContainer()
        {
            // Check for the existence of /.dockerenv file
            if (File.Exists("/.dockerenv"))
                return true;

            // Check for cgroup
            if (File.Exists("/proc/1/cgroup"))
            {
                var content = File.ReadAllText("/proc/1/cgroup");
                return content.Contains("docker") || content.Contains("kubepods");
            }

            // Check for environment variable set in Dockerfile
            return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER"));
        }
    }
}