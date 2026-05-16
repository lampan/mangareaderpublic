using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Polly;

namespace MangaReaderAPI.Data.Services
{
    /// <summary>
    /// Implementation of the database initializer with Docker-friendly connection handling
    /// </summary>
    public class DatabaseInitializer : IDatabaseInitializer
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;
        private readonly ILogger<DatabaseInitializer> _logger;
        private readonly IConfiguration _configuration;

        public DatabaseInitializer(
            IDbContextFactory<AppDbContext> contextFactory,
            ILogger<DatabaseInitializer> logger,
            IConfiguration configuration)
        {
            _contextFactory = contextFactory;
            _logger = logger;
            _configuration = configuration;
        }

        /// <inheritdoc />
        public async Task InitializeDatabaseAsync(CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("Initializing database...");

            try
            {
                // Create a retry policy for database connection
                var retryPolicy = Policy
                    .Handle<NpgsqlException>()
                    .Or<PostgresException>()
                    .WaitAndRetryAsync(
                        retryCount: 5,
                        sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)),
                        onRetry: (exception, timeSpan, retryCount, context) =>
                        {
                            _logger.LogWarning(
                                exception,
                                "Error connecting to database (Attempt {RetryCount}). Retrying in {RetryTimeSpan}...",
                                retryCount,
                                timeSpan);
                        });

                // Execute with retry policy
                await retryPolicy.ExecuteAsync(async () =>
                {
                    using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

                    // Check if migration is needed
                    if (await NeedsMigrationAsync(cancellationToken))
                    {
                        _logger.LogInformation("Database needs migration. Applying pending migrations...");
                        await MigrateDatabaseAsync(cancellationToken);
                    }
                    else
                    {
                        _logger.LogInformation("Database is up to date. No migrations needed.");
                    }

                    // Seed the database if needed
                    await SeedDatabaseAsync(cancellationToken);
                });

                _logger.LogInformation("Database initialization completed successfully.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while initializing the database.");
                throw;
            }
        }

        /// <inheritdoc />
        public async Task MigrateDatabaseAsync(CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("Migrating database...");

            try
            {
                using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

                // Apply any pending migrations
                await context.Database.MigrateAsync(cancellationToken);

                // Fix GIN indexes (custom logic for search performance)
                await MangaReaderAPI.Extensions.DatabaseExtensions.FixGinIndexesAsync(context, _logger);

                _logger.LogInformation("Database migration completed successfully.");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while migrating the database.");
                throw;
            }
        }

        /// <inheritdoc />
        public async Task SeedDatabaseAsync(CancellationToken cancellationToken = default)
        {
            _logger.LogInformation("Checking if database needs seeding...");

            try
            {
                using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

                // Check if AspNetUsers table exists
                bool tableExists = await TableExistsAsync(context, "AspNetUsers", cancellationToken);
                if (!tableExists)
                {
                    _logger.LogWarning("AspNetUsers table does not exist. Creating Identity schema...");

                    // Create the Identity schema
                    var script = context.Database.GenerateCreateScript();
                    await context.Database.ExecuteSqlRawAsync(script, cancellationToken);

                    // Verify the table was created
                    tableExists = await TableExistsAsync(context, "AspNetUsers", cancellationToken);
                    if (!tableExists)
                    {
                        _logger.LogError("Failed to create AspNetUsers table. Skipping user seeding.");
                        return;
                    }

                    _logger.LogInformation("Identity schema created successfully.");
                }

                // Check if database is empty and needs seeding
                bool needsSeeding = !(await context.Users.AnyAsync(cancellationToken));

                if (needsSeeding)
                {
                    _logger.LogInformation("Database is empty. Seeding initial data...");

                    // Add your seeding logic here
                    // Example: await SeedCategoriesAsync(context, cancellationToken);

                    await context.SaveChangesAsync(cancellationToken);
                    _logger.LogInformation("Database seeding completed successfully.");
                }
                else
                {
                    _logger.LogInformation("Database already contains data. Skipping seeding.");
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while seeding the database.");
                throw;
            }
        }

        private async Task<bool> TableExistsAsync(AppDbContext context, string tableName, CancellationToken cancellationToken = default)
        {
            try
            {
                // For PostgreSQL, check if the table exists in the information_schema
                var sql = @"
                    SELECT EXISTS (
                        SELECT FROM information_schema.tables 
                        WHERE table_schema = 'public' 
                        AND table_name = @tableName
                    );";

                var parameter = new Npgsql.NpgsqlParameter("@tableName", tableName);

                var connection = context.Database.GetDbConnection();
                await connection.OpenAsync(cancellationToken);

                using var command = connection.CreateCommand();
                command.CommandText = sql;
                command.Parameters.Add(parameter);

                var result = await command.ExecuteScalarAsync(cancellationToken);
                return (result as bool?) ?? false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking if table {TableName} exists", tableName);
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<bool> NeedsMigrationAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

                // Check if there are any pending migrations
                var pendingMigrations = await context.Database.GetPendingMigrationsAsync(cancellationToken);
                return pendingMigrations.Any();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while checking for pending migrations.");
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<IEnumerable<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);

                // Get all pending migrations
                return await context.Database.GetPendingMigrationsAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred while getting pending migrations.");
                throw;
            }
        }

        /// <inheritdoc />
        public async Task<bool> CanConnectAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
                return await context.Database.CanConnectAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Cannot connect to the database.");
                return false;
            }
        }
    }
}