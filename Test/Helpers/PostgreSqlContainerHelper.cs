using System;
using System.Threading;
using System.Threading.Tasks;
using MangaReaderAPI.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using Testcontainers.PostgreSql;

namespace Test.Helpers
{
    /// <summary>
    /// Helper class for PostgreSQL TestContainers
    /// </summary>
    public static partial class PostgreSqlContainerHelper
    {
        /// <summary>
        /// Configures a PostgreSQL container with the pg_trgm extension
        /// </summary>
        /// <param name="builder">The PostgreSQL container builder</param>
        /// <returns>The configured builder</returns>
        public static PostgreSqlBuilder ConfigureWithPgTrgm(this PostgreSqlBuilder builder)
        {
            return builder
                // Install the postgresql-contrib package which includes pg_trgm
                .WithCommand("postgres -c shared_preload_libraries=pg_trgm")
                // Add initialization script to create the extension
                .WithDatabase("mangareader")
                .WithUsername("mangauser")
                .WithPassword("mangapassword")
                .WithStartupCallback(async (container, ct) =>
                {
                    // Get the connection string
                    var connectionString = container.GetConnectionString();

                    // Create a connection to execute the SQL command
                    using var connection = new NpgsqlConnection(connectionString);
                    await connection.OpenAsync(ct);

                    // Create the extension
                    using var command = connection.CreateCommand();
                    command.CommandText = "CREATE EXTENSION IF NOT EXISTS pg_trgm;";
                    await command.ExecuteNonQueryAsync(ct);
                });
        }

        /// <summary>
        /// Waits for the PostgreSQL database to be fully ready with a retry mechanism
        /// </summary>
        /// <param name="connectionString">The connection string to the database</param>
        /// <param name="maxRetries">Maximum number of retry attempts</param>
        /// <param name="retryDelayMs">Delay between retries in milliseconds</param>
        /// <param name="logger">Optional logger</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task WaitForDatabaseReadyAsync(
            string connectionString,
            int maxRetries = 10,
            int retryDelayMs = 1000,
            ILogger? logger = null)
        {
            int retryCount = 0;
            bool isReady = false;

            while (!isReady && retryCount < maxRetries)
            {
                try
                {
                    using var connection = new NpgsqlConnection(connectionString);
                    await connection.OpenAsync();

                    // Execute a simple query to verify the database is ready
                    using var command = connection.CreateCommand();
                    command.CommandText = "SELECT 1";
                    await command.ExecuteScalarAsync();

                    isReady = true;
                    if (logger != null) LogDatabaseReady(logger);
                }
                catch (Exception ex)
                {
                    retryCount++;
                    if (logger != null) LogDatabaseNotReady(logger, retryCount, maxRetries, ex.Message);

                    if (retryCount < maxRetries)
                    {
                        await Task.Delay(retryDelayMs);
                    }
                    else
                    {
                        if (logger != null) LogDatabaseConnectFailed(logger, maxRetries);
                        throw new TimeoutException($"Database not ready after {maxRetries} attempts", ex);
                    }
                }
            }
        }

        /// <summary>
        /// Fixes GIN indexes in a test database
        /// </summary>
        /// <param name="dbContext">The database context</param>
        /// <param name="logger">Optional logger</param>
        /// <returns>A task representing the asynchronous operation</returns>
        public static async Task FixGinIndexesInTestDatabaseAsync(DbContext dbContext, ILogger? logger = null)
        {
            try
            {
                if (logger != null) LogFixingGinIndexes(logger);

                // Use the extension method to fix GIN indexes
                await dbContext.FixGinIndexesAsync(logger);

                if (logger != null) LogGinIndexesFixed(logger);
            }
            catch (Exception ex)
            {
                if (logger != null) LogFixGinIndexesError(logger, ex.Message, ex);
                throw;
            }
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Database is ready")]
        static partial void LogDatabaseReady(ILogger logger);

        [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Database not ready yet (attempt {RetryCount}/{MaxRetries}): {Message}")]
        static partial void LogDatabaseNotReady(ILogger logger, int retryCount, int maxRetries, string message);

        [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Failed to connect to database after {MaxRetries} attempts")]
        static partial void LogDatabaseConnectFailed(ILogger logger, int maxRetries);

        [LoggerMessage(EventId = 4, Level = LogLevel.Information, Message = "Fixing GIN indexes in test database...")]
        static partial void LogFixingGinIndexes(ILogger logger);

        [LoggerMessage(EventId = 5, Level = LogLevel.Information, Message = "GIN indexes fixed successfully in test database.")]
        static partial void LogGinIndexesFixed(ILogger logger);

        [LoggerMessage(EventId = 6, Level = LogLevel.Error, Message = "Error fixing GIN indexes in test database: {Message}")]
        static partial void LogFixGinIndexesError(ILogger logger, string message, Exception ex);
    }
}