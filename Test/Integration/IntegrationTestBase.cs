using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data.Messaging.Consumers;
using Moq;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Serilog;
using Serilog.Events;
using Test.Helpers;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Testcontainers.RabbitMq;
using MassTransit;
using StackExchange.Redis;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration
{
    [Trait("Category", "Integration")]
    [Collection("PostgreSqlContainer")]
    public abstract class IntegrationTestBase : IAsyncLifetime
    {
        protected readonly ITestOutputHelper Output;
        protected readonly PostgreSqlContainer PostgreSqlContainer;
        protected WebApplicationFactory<Program>? Factory;
        protected HttpClient? Client;
        protected readonly PostgreSqlContainerFixture ContainerFixture;
        protected AppDbContext? DbContext;
        protected readonly MangaTestDataGenerator TestDataGenerator;

        protected IntegrationTestBase(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
        {
            Output = output;
            ContainerFixture = containerFixture;
            PostgreSqlContainer = containerFixture.PostgreSqlContainer;
            TestDataGenerator = new MangaTestDataGenerator();

            // Set the logger for the container fixture
            containerFixture.SetLogger(output);

            // Set up Serilog with minimal logging for tests (only warnings and errors by default)
            // This prevents flooding test output with EF Core commands and cache operations
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Warning()
                .MinimumLevel.Override("Test", LogEventLevel.Information) // Allow test output
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning) // Suppress EF Core info/debug
                .MinimumLevel.Override("MangaReaderAPI.Data.Repositories", LogEventLevel.Warning) // Suppress repository cache logs
                .MinimumLevel.Override("CacheService", LogEventLevel.Warning) // Suppress cache service logs
                .MinimumLevel.Override("MangaReaderAPI.Data.Messaging.Consumers", LogEventLevel.Information) // Show consumer logs
                .MinimumLevel.Override("MangaReaderAPI.Services.MangaFileScanner", LogEventLevel.Information) // Show scanner logs
                .MinimumLevel.Override("MassTransit", LogEventLevel.Information) // Show MassTransit logs
                .WriteTo.TestOutput(output)
                .CreateLogger();
        }

        /// <summary>
        /// Whether to reset the database before each test. Defaults to true.
        /// Classes that only perform read operations can set this to false to improve performance.
        /// </summary>
        protected virtual bool ResetDatabaseBeforeTest => true;

        private static readonly object _factoryLock = new object();

        public virtual async Task InitializeAsync()
        {
            Output.WriteLine("Starting IntegrationTestBase initialization");

            try
            {
                // The container is already started by the fixture, so we don't need to start it here
                Output.WriteLine($"Using shared PostgreSQL container with connection string: {PostgreSqlContainer.GetConnectionString()}");

                // Create the base factory if it doesn't exist
                if (ContainerFixture.BaseFactory == null)
                {
                    lock (_factoryLock)
                    {
                        if (ContainerFixture.BaseFactory == null)
                        {
                            Output.WriteLine("Bootstrapping shared WebApplicationFactory");
                            ContainerFixture.BaseFactory = new WebApplicationFactory<Program>()
                                .WithWebHostBuilder(builder =>
                                {
                                    builder.UseEnvironment("Test");
                                });
                        }
                    }
                }

                // Create the test server with custom services by building on top of the shared factory
                Factory = ContainerFixture.BaseFactory.WithWebHostBuilder(builder =>
                {
                    builder.ConfigureAppConfiguration((context, config) =>
                    {
                        ConfigureAppConfiguration(config);
                    });

                    // Configure a WebRootPath for the test environment to prevent NSwag errors
                    var testWebRoot = Path.Combine(Path.GetTempPath(), "MangaReaderV3Tests_wwwroot");
                    Directory.CreateDirectory(testWebRoot);
                    builder.UseWebRoot(testWebRoot);

                    builder.ConfigureServices(services =>
                    {
                        // Remove problematic services
                        RemoveService(services, typeof(DbContextOptions<AppDbContext>));
                        RemoveService(services, typeof(DbContextOptions));
                        RemoveService(services, typeof(IDbContextFactory<AppDbContext>));
                        RemoveService(services, typeof(IDatabaseInitializer));

                        // Remove Hangfire services to prevent database connection attempts
                        RemoveService(services, typeof(Hangfire.BackgroundJobServer));
                        RemoveService(services, typeof(Hangfire.IRecurringJobManager));

                        // Remove MangaDirectoryWatcherService to prevent background file scanning
                        RemoveService(services, typeof(MangaDirectoryWatcherService));

                        // Also remove it as an IHostedService if it was registered that way
                        var hostedServices = services.Where(d => d.ServiceType == typeof(IHostedService)).ToList();
                        foreach (var hostedService in hostedServices)
                        {
                            if (hostedService.ImplementationFactory?.Method.ReturnType == typeof(MangaDirectoryWatcherService) ||
                                hostedService.ImplementationType == typeof(MangaDirectoryWatcherService) ||
                                hostedService.ImplementationType == typeof(SystemConfigSeederService))
                            {
                                services.Remove(hostedService);
                            }
                        }

                        // Remove SystemConfigSeederService singleton so the startup pipeline skips it.
                        // It's registered as AddSingleton<SystemConfigSeederService>() (not IHostedService),
                        // then resolved directly in Program.cs startup. Without this removal it hits the DB
                        // before EnsureCreated runs, fails, and Polly retries for ~44s per test class.
                        RemoveService(services, typeof(SystemConfigSeederService));
                        RemoveService(services, typeof(Hangfire.JobStorage));
                        RemoveService(services, typeof(Hangfire.IBackgroundJobClient));

                        // Remove all Hangfire hosted services
                        var hangfireHostedServices = services
                            .Where(d => d.ServiceType == typeof(IHostedService) &&
                                       d.ImplementationType?.FullName?.Contains("Hangfire") == true)
                            .ToList();
                        foreach (var service in hangfireHostedServices)
                        {
                            services.Remove(service);
                        }

                        // Add mock Hangfire client (MangaRepository needs IBackgroundJobClient in its constructor)
                        services.AddSingleton<Hangfire.IBackgroundJobClient>(sp =>
                            new MockBackgroundJobClient());

                        // Add a mock LogConfigurationStartupFilter to prevent service collection modification
                        services.AddSingleton<IStartupFilter, MockLogConfigurationStartupFilter>();

                        // Add a mock DatabaseInitializer that does nothing to prevent migrations
                        services.AddSingleton<IDatabaseInitializer>(sp =>
                            new MockDatabaseInitializer());

                        // Add real PendingJobService for integration tests
                        services.AddSingleton<IPendingJobService, PendingJobService>();

                        // Add mock SystemConfigService with realistic config values for integration tests.
                        // Key-specific overrides ensure tests exercise real config paths, not just caller defaults.
                        var configMock = new Mock<ISystemConfigService>();
                        // Default fallback: return caller's default for any unspecified key
                        configMock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<int>()))
                            .Returns((string key, int def) => def);
                        configMock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<bool>()))
                            .Returns((string key, bool def) => def);
                        configMock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<double>()))
                            .Returns((string key, double def) => def);
                        configMock.Setup(x => x.GetValue(It.IsAny<string>(), It.IsAny<string>()))
                            .Returns((string key, string def) => def);
                        // Key-specific overrides matching production seeded values
                        configMock.Setup(x => x.GetValue("Cache.DefaultTTLMinutes", It.IsAny<int>())).Returns(5);
                        configMock.Setup(x => x.GetValue("Cache.LongTTLMinutes", It.IsAny<int>())).Returns(60);
                        configMock.Setup(x => x.GetValue("Cache.ShortTTLMinutes", It.IsAny<int>())).Returns(1);
                        configMock.Setup(x => x.GetValue("Cache.PruneMaxItems", It.IsAny<int>())).Returns(1000);
                        configMock.Setup(x => x.GetValue("FileProcessing.ScanBatchSize", It.IsAny<int>())).Returns(100);
                        configMock.Setup(x => x.GetValue("FileProcessing.BulkThreshold", It.IsAny<int>())).Returns(50);
                        configMock.Setup(x => x.GetValue("FileProcessing.ThumbnailMaxDimension", It.IsAny<int>())).Returns(600);
                        configMock.Setup(x => x.GetValue("AniListApi.MinimumMatchScore", It.IsAny<int>())).Returns(90);
                        configMock.Setup(x => x.GetValue("AniListApi.RateLimitSeconds", It.IsAny<int>())).Returns(6);
                        configMock.Setup(x => x.GetValue("AniListApi.Enabled", It.IsAny<bool>())).Returns(true);
                        configMock.Setup(x => x.GetValue("Performance.MetricsHistoryLimit", It.IsAny<int>())).Returns(100);
                        configMock.Setup(x => x.GetValue("Security.LockoutDurationMinutes", It.IsAny<int>())).Returns(15);
                        services.AddSingleton<ISystemConfigService>(sp => configMock.Object);

                        // Add a custom DbContextFactory
                        services.AddSingleton<IDbContextFactory<AppDbContext>>(sp =>
                            new TestDbContextFactory(PostgreSqlContainer.GetConnectionString()));

                        // Configure the DbContext to use the PostgreSQL container with reduced logging
                        services.AddDbContext<AppDbContext>(options =>
                        {
                            options.UseNpgsql(PostgreSqlContainer.GetConnectionString());
                            // Disable sensitive data logging and reduce command logging
                            options.EnableSensitiveDataLogging(false);
                        });

                        // Override logging configuration to reduce noise in tests
                        services.AddLogging(logging =>
                        {
                            logging.ClearProviders();
                            logging.SetMinimumLevel(LogLevel.Warning);
                            logging.AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.Warning);
                            logging.AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning);
                            logging.AddFilter("MangaReaderAPI.Data.Repositories", LogLevel.Warning);
                            logging.AddFilter("CacheService", LogLevel.Warning);
                            // Enable logging for MassTransit and Consumers to debug message flow
                            logging.AddFilter("MassTransit", LogLevel.Information);
                            logging.AddFilter("MangaReaderAPI.Data.Messaging.Consumers", LogLevel.Information);
                            logging.AddFilter("MangaReaderAPI.Services.MangaFileScanner", LogLevel.Information);
                            logging.AddConsole(); // Add console output so logs appear in test output
                        });

                        // Configure additional services
                        ConfigureServices(services);
                    });
                });

                // Create an HTTP client
                Client = Factory.CreateClient();

                // Create a DbContext for seeding/cleaning
                var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();
                optionsBuilder.UseNpgsql(PostgreSqlContainer.GetConnectionString());
                DbContext = new AppDbContext(optionsBuilder.Options);

                // If this test instance needs a fresh starting point
                if (ResetDatabaseBeforeTest)
                {
                    Output.WriteLine("Resetting database for test instance");
                    await ContainerFixture.CleanDatabaseAsync(DbContext);
                    await ContainerFixture.CleanRedisAsync();
                    await SeedDatabase(DbContext);
                }
                else
                {
                    // Ensure base seed exists for the entire collection
                    await ContainerFixture.EnsureBaseSeedAsync(SeedDatabase);
                }

                Output.WriteLine("IntegrationTestBase initialization completed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error during IntegrationTestBase initialization: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                Output.WriteLine(ex.StackTrace);
                throw;
            }
        }

        public virtual async Task DisposeAsync()
        {
            Output.WriteLine("Disposing IntegrationTestBase");

            try
            {
                // Dispose the factory first to close all connections
                if (Factory != null)
                {
                    Output.WriteLine("Disposing WebApplicationFactory");
                    Factory.Dispose();
                    Factory = null;
                }

                // Dispose the DbContext
                if (DbContext != null)
                {
                    Output.WriteLine("Disposing DbContext");
                    await DbContext.DisposeAsync();
                    DbContext = null;
                }

                // We don't stop the container here as it's managed by the fixture

                Output.WriteLine("IntegrationTestBase disposed successfully");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error during IntegrationTestBase disposal: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.Message}");
                }
                Output.WriteLine(ex.StackTrace);
                // Don't rethrow to ensure cleanup continues
            }
        }

        protected virtual void ConfigureAppConfiguration(IConfigurationBuilder config)
        {
            // Make the test appsettings file optional to avoid file not found errors
            config.AddJsonFile("appsettings.Test.json", optional: true, reloadOnChange: true);

            // Add in-memory configuration with test settings
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = PostgreSqlContainer.GetConnectionString(),
                ["ConnectionStrings:Redis"] = ContainerFixture.RedisContainer.GetConnectionString(),
                ["AppSettings:IsTestEnvironment"] = "true",
                ["AppSettings:DisableAutoScan"] = "true",
                ["MangaDirectoryWatcher:TestMode"] = "true",
                ["JWT:Secret"] = "Test_JWT_Secret_Key_For_Integration_Tests_Only_12345",
                ["RabbitMQ:Password"] = "guest",
                ["Admin:Email"] = "admin@example.com",
                ["Admin:Password"] = "SecurePassword123!",
                ["Security:AllowPublicRegistration"] = "true"
            });
        }

        protected virtual void ConfigureServices(IServiceCollection services)
        {
            // Register required services for controllers
            services.AddScoped<IMangaRepository, MangaRepository>();

            // Add real Redis
            services.AddSingleton<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(ContainerFixture.RedisContainer.GetConnectionString()));
            services.AddStackExchangeRedisCache(options =>
            {
                options.Configuration = ContainerFixture.RedisContainer.GetConnectionString();
                options.InstanceName = "Test_";
            });
            services.AddScoped<ICacheService, CacheService>();

            // Remove existing MassTransit configuration from Program.cs
            var massTransitDescriptors = services.Where(d =>
                d.ServiceType.FullName?.Contains("MassTransit") == true ||
                d.ServiceType == typeof(IBus) ||
                d.ServiceType == typeof(IPublishEndpoint) ||
                d.ServiceType == typeof(ISendEndpointProvider) ||
                (d.ServiceType == typeof(IHostedService) &&
                 d.ImplementationType?.FullName?.Contains("MassTransit") == true)).ToList();
            foreach (var descriptor in massTransitDescriptors)
            {
                services.Remove(descriptor);
            }

            // Use MassTransit Test Harness with InMemory transport for integration tests
            // This automatically starts the bus and processes messages synchronously
            services.AddMassTransitTestHarness(x =>
            {
                // Register all consumers for background processing tests
                x.AddConsumer<ProcessMangaThumbnailConsumer>()
                    .Endpoint(e => e.ConcurrentMessageLimit = 5);

                x.AddConsumer<ProcessMangaMetadataConsumer>()
                    .Endpoint(e => e.ConcurrentMessageLimit = 5);

                x.AddConsumer<ScanDirectoryConsumer>()
                    .Endpoint(e => e.ConcurrentMessageLimit = 5);

                x.AddConsumer<ProcessMangaFileConsumer>()
                    .Endpoint(e => e.ConcurrentMessageLimit = 5);

                x.AddConsumer<ProcessMangaBatchConsumer>()
                    .Endpoint(e => e.ConcurrentMessageLimit = 5);

                // Use InMemory transport for testing - this ensures messages are processed
                x.UsingInMemory((context, cfg) =>
                {
                    cfg.ConfigureEndpoints(context);
                });
            });

            services.AddScoped<IDatabaseQuery<AppDbContext>, DatabaseQuery<AppDbContext>>();
            services.AddScoped<MangaRelationshipHandler>();

            // Add Swagger services for integration tests
            services.AddEndpointsApiExplorer();

            // Add test authentication scheme that allows tests to authenticate as Admin
            services.AddAuthentication(options =>
            {
                // We define a wrapper scheme that forwards to the appropriate scheme based on headers
                options.DefaultScheme = "TestForwarder";
                options.DefaultAuthenticateScheme = "TestForwarder";
                options.DefaultChallengeScheme = "TestForwarder";
            })
            .AddScheme<AuthenticationSchemeOptions, TestAuthHandler>(
                TestAuthHandler.AuthScheme, options => { })
            .AddPolicyScheme("TestForwarder", "TestForwarder", options =>
            {
                options.ForwardDefaultSelector = context =>
                {
                    if (context.Request.Headers.ContainsKey(TestAuthHandler.AdminAuthHeader))
                    {
                        return TestAuthHandler.AuthScheme;
                    }
                    return JwtBearerDefaults.AuthenticationScheme;
                };
            });

            // Ensure our forwarder is the default, overriding Program.cs settings
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultScheme = "TestForwarder";
                options.DefaultAuthenticateScheme = "TestForwarder";
                options.DefaultChallengeScheme = "TestForwarder";
            });

            // Override in derived classes to configure additional services
        }

        /// <summary>
        /// Creates an HttpClient that authenticates as an Admin user.
        /// Use this for tests that hit endpoints requiring Admin authorization.
        /// </summary>
        protected HttpClient CreateAdminClient()
        {
            var client = Factory!.CreateClient();
            client.DefaultRequestHeaders.Add(TestAuthHandler.AdminAuthHeader, "true");
            return client;
        }

        protected virtual Task SeedDatabase(AppDbContext dbContext)
        {
            // Default implementation uses the TestDataGenerator to seed basic test data
            // Override in derived classes to seed custom test data
            Output.WriteLine("Seeding database with basic test data");
            TestDataGenerator.SeedBasicTestData(dbContext);
            return Task.CompletedTask;
        }

        private void RemoveService(IServiceCollection services, Type serviceType)
        {
            var descriptor = services.FirstOrDefault(d => d.ServiceType == serviceType);
            if (descriptor != null)
            {
                services.Remove(descriptor);
            }
        }
    }

    /// <summary>
    /// Mock implementation of IDatabaseInitializer that does nothing
    /// </summary>
    public class MockDatabaseInitializer : IDatabaseInitializer
    {
        public Task<bool> CanConnectAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<IEnumerable<string>> GetPendingMigrationsAsync(CancellationToken cancellationToken = default) => Task.FromResult<IEnumerable<string>>(Array.Empty<string>());
        public Task InitializeDatabaseAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task MigrateDatabaseAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> NeedsMigrationAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task SeedDatabaseAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    /// <summary>
    /// Mock implementation of LogConfigurationStartupFilter that does nothing
    /// </summary>
    public class MockLogConfigurationStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app => next(app);
        }
    }

    /// <summary>
    /// Mock implementation of IBackgroundJobClient that does nothing
    /// </summary>
    public class MockBackgroundJobClient : Hangfire.IBackgroundJobClient
    {
        public bool ChangeState(string jobId, Hangfire.States.IState state, string expectedState)
        {
            return true;
        }

        public string Create(Hangfire.Common.Job job, Hangfire.States.IState state)
        {
            return "mock-job-id";
        }
    }

    /// <summary>
    /// Test authentication handler that allows tests to authenticate as any user/role
    /// </summary>
    public class TestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
    {
        public const string AuthScheme = "TestScheme";
        public const string AdminAuthHeader = "X-Test-Admin";

        public TestAuthHandler(
            IOptionsMonitor<AuthenticationSchemeOptions> options,
            ILoggerFactory logger,
            UrlEncoder encoder)
            : base(options, logger, encoder)
        {
        }

        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            // Check if this is an Admin-authenticated request
            if (Request.Headers.ContainsKey(AdminAuthHeader))
            {
                var claims = new[]
                {
                    new Claim(ClaimTypes.Name, "TestAdmin"),
                    new Claim(ClaimTypes.NameIdentifier, "test-admin-id"),
                    new Claim(ClaimTypes.Role, "Admin")
                };
                var identity = new ClaimsIdentity(claims, AuthScheme);
                var principal = new ClaimsPrincipal(identity);
                var ticket = new AuthenticationTicket(principal, AuthScheme);
                return Task.FromResult(AuthenticateResult.Success(ticket));
            }

            // For other requests, return no result (allows anonymous access)
            return Task.FromResult(AuthenticateResult.NoResult());
        }
    }

    /// <summary>
    /// Mock implementation of IPendingJobService that does nothing
    /// </summary>
    public class MockPendingJobService : IPendingJobService
    {
        public Task<bool> TryAddPendingJobAsync(string jobType, string identifier, TimeSpan? ttl = null)
        {
            return Task.FromResult(true);
        }

        public Task RemovePendingJobAsync(string jobType, string identifier)
        {
            return Task.CompletedTask;
        }

        public Task<bool> IsJobPendingAsync(string jobType, string identifier)
        {
            return Task.FromResult(false);
        }

        public Task<bool> StartJobAsync(string jobType, string identifier)
        {
            return Task.FromResult(true);
        }

        public Task BulkAddPendingJobsAsync(string jobType, IEnumerable<string> identifiers)
        {
            return Task.CompletedTask;
        }

        public Task FailJobAsync(string jobType, string identifier, string reason)
        {
            return Task.CompletedTask;
        }

        public Task<int> MarkStaleJobsAsync(TimeSpan timeout)
        {
            return Task.FromResult(0);
        }
    }
}