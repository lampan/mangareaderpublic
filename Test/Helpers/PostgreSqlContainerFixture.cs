using System;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Testcontainers.RabbitMq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Helpers
{
    /// <summary>
    /// A shared PostgreSQL container fixture that can be reused across test classes
    /// </summary>
    public class PostgreSqlContainerFixture : IAsyncLifetime
    {
        private ILogger? _logger;
        public PostgreSqlContainer PostgreSqlContainer { get; }
        public RedisContainer RedisContainer { get; }
        public RabbitMqContainer RabbitMqContainer { get; }
        public WebApplicationFactory<Program>? BaseFactory { get; set; }
        public bool BaseSeedPerformed { get; set; }
        private bool _schemaInitialized;
        private static readonly object _seedLock = new object();

        public PostgreSqlContainerFixture()
        {
            // Configure PostgreSQL container
            PostgreSqlContainer = new PostgreSqlBuilder()
                .WithImage("postgres:14")
                .WithDatabase("mangareader_test")
                .WithUsername("postgres")
                .WithPassword("postgres")
                .WithCleanUp(true)
                .Build();

            RedisContainer = new RedisBuilder()
                .WithImage("redis:7-alpine")
                .WithCleanUp(true)
                .Build();

            RabbitMqContainer = new RabbitMqBuilder()
                .WithImage("rabbitmq:3-management-alpine")
                .WithUsername("mangauser")
                .WithPassword("mangapassword")
                .WithCleanUp(true)
                .Build();
        }

        public void SetLogger(ITestOutputHelper output)
        {
            _logger = TestLoggerFactory.CreateLogger<PostgreSqlContainerFixture>(output);
            _logger.LogInformation("Logger set for PostgreSQL container fixture");
        }

        public async Task InitializeAsync()
        {
            Console.WriteLine("Starting PostgreSQL container fixture");

            try
            {
                // Start the PostgreSQL container with a timeout
                var containerStartTask = PostgreSqlContainer.StartAsync();
                var timeoutTask = Task.Delay(TimeSpan.FromMinutes(5));

                var completedTask = await Task.WhenAny(containerStartTask, timeoutTask);
                if (completedTask == timeoutTask)
                {
                    throw new TimeoutException("PostgreSQL container startup timed out after 5 minutes");
                }

                await containerStartTask; // Ensure any exceptions are propagated

                Console.WriteLine($"PostgreSQL container started with connection string: {PostgreSqlContainer.GetConnectionString()}");

                // Start Redis and RabbitMQ
                await RedisContainer.StartAsync();
                Console.WriteLine($"Redis container started on {RedisContainer.GetConnectionString()}");

                await RabbitMqContainer.StartAsync();
                Console.WriteLine("RabbitMQ container started");

                _logger?.LogInformation("All infrastructure containers started successfully");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error starting PostgreSQL container: {ex.Message}");
                _logger?.LogError("Error starting PostgreSQL container: {ErrorMessage}", ex.Message);
                throw;
            }
        }

        public async Task DisposeAsync()
        {
            Console.WriteLine("Disposing PostgreSQL container fixture");
            _logger?.LogInformation("Disposing PostgreSQL container fixture");

            try
            {
                // Stop the container with a timeout
                var stopTask = PostgreSqlContainer.StopAsync();
                var timeoutTask = Task.Delay(TimeSpan.FromMinutes(2));

                var completedTask = await Task.WhenAny(stopTask, timeoutTask);
                if (completedTask == timeoutTask)
                {
                    Console.WriteLine("PostgreSQL container stop timed out after 2 minutes");
                    _logger?.LogWarning("PostgreSQL container stop timed out after 2 minutes");
                    // Continue with disposal even if timeout occurs
                }
                else
                {
                    await stopTask; // Ensure any exceptions are propagated
                }

                Console.WriteLine("PostgreSQL container stopped");

                await RedisContainer.StopAsync();
                Console.WriteLine("Redis container stopped");

                await RabbitMqContainer.StopAsync();
                Console.WriteLine("RabbitMQ container stopped");

                _logger?.LogInformation("All infrastructure containers stopped");

                // Dispose the common factory
                if (BaseFactory != null)
                {
                    BaseFactory.Dispose();
                    BaseFactory = null;
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error during PostgreSQL container disposal: {ex.Message}");
                _logger?.LogError("Error during PostgreSQL container disposal: {ErrorMessage}", ex.Message);
                // Don't rethrow to ensure cleanup continues
            }
        }

        private async Task EnsureSchemaInitializedAsync(AppDbContext dbContext)
        {
            if (_schemaInitialized) return;

            _logger?.LogInformation("Initializing database schema...");
            try
            {
                // Ensure database is created
                await dbContext.Database.EnsureCreatedAsync();
                _schemaInitialized = true;
                _logger?.LogInformation("Database schema initialized successfully");
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to initialize database schema");
                throw;
            }
        }

        /// <summary>
        /// Cleans all data from the database without stopping the container
        /// </summary>
        public async Task CleanDatabaseAsync(AppDbContext dbContext)
        {
            await EnsureSchemaInitializedAsync(dbContext);

            _logger?.LogInformation("Cleaning database for next test");
            await DatabaseHelper.ClearAllData(dbContext);

            // Result of cleaning is that the base seed is gone.
            // We must reset the flag so subsequent tests know to re-seed.
            BaseSeedPerformed = false;
        }

        public async Task EnsureBaseSeedAsync(Func<AppDbContext, Task> seedAction)
        {
            if (BaseSeedPerformed) return;

            lock (_seedLock)
            {
                if (BaseSeedPerformed) return;

                _logger?.LogInformation("Performing one-time base seed for the test collection");
                Console.WriteLine("Performing one-time base seed for the test collection");

                var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
                optionsBuilder.UseNpgsql(PostgreSqlContainer.GetConnectionString());

                using var dbContext = new AppDbContext(optionsBuilder.Options);

                // Ensure schema exists before seeding
                EnsureSchemaInitializedAsync(dbContext).GetAwaiter().GetResult();

                // Clear any existing data to prevent duplicates if the flag was reset 
                // but data persists (e.g. from tests that inserted data but flagged as dirty)
                DatabaseHelper.ClearAllData(dbContext).Wait();

                seedAction(dbContext).Wait();

                BaseSeedPerformed = true;
            }
            await Task.CompletedTask;
        }

        /// <summary>
        /// Cleans all data from Redis
        /// </summary>
        public async Task CleanRedisAsync()
        {
            _logger?.LogInformation("Cleaning Redis for next test");
            try
            {
                var connectionString = RedisContainer.GetConnectionString() + ",allowAdmin=true";
                using var redis = StackExchange.Redis.ConnectionMultiplexer.Connect(connectionString);
                var server = redis.GetServer(redis.GetEndPoints()[0]);
                await server.FlushAllDatabasesAsync();
            }
            catch (Exception ex)
            {
                _logger?.LogError(ex, "Failed to clean Redis");
                Console.WriteLine($"Failed to clean Redis: {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Collection definition for tests that share the PostgreSQL container
    /// </summary>
    [CollectionDefinition("PostgreSqlContainer")]
    public class PostgreSqlContainerCollection : ICollectionFixture<PostgreSqlContainerFixture>
    {
        // This class has no code, and is never created.
        // Its purpose is to be the place to apply [CollectionDefinition] and all the
        // ICollectionFixture<> interfaces.
    }
}