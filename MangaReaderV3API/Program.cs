using System.Reflection;
using System.Text;
using MangaReaderAPI.Data.Interceptors;
using Hangfire;
using Hangfire.PostgreSql;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Repositories;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Extensions;
using MangaReaderAPI.Middleware;
using MangaReaderAPI.Models;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Polly;
using MassTransit;
using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderAPI.Monitoring;
using StackExchange.Redis;
using MangaReaderAPI.Security;

using MangaReaderAPI;

Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Program started");

// Manually create builder to control configuration sources and avoid slow User Secrets in Docker
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = Directory.GetCurrentDirectory()
});

// Clear default sources (which include User Secrets in Dev) and explicitly add only fast sources
builder.Configuration.Sources.Clear();
builder.Configuration.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
builder.Configuration.AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true, reloadOnChange: true);
builder.Configuration.AddEnvironmentVariables();
builder.Configuration.AddCommandLine(args);

// Map flat environment variables to configuration paths (useful for local debugging without Docker Compose mapping)
var jwtSecret = Environment.GetEnvironmentVariable("JWT_SECRET");
if (!string.IsNullOrEmpty(jwtSecret)) builder.Configuration["JWT:Secret"] = jwtSecret;

// Auto-generate JWT secret on first run if none was provided.
// Persisted to ${JWT_SECRET_STATE_DIR}/jwt-secret.txt so the same secret survives restarts.
// Mount a Docker volume at that directory in production; otherwise restarts invalidate tokens.
var currentJwt = builder.Configuration["JWT:Secret"];
if (string.IsNullOrEmpty(currentJwt) || currentJwt == "<Set_In_Environment_Variables>")
{
    var stateDir = Environment.GetEnvironmentVariable("JWT_SECRET_STATE_DIR")
        ?? Path.Combine(AppContext.BaseDirectory, "data");
    Directory.CreateDirectory(stateDir);
    var secretFile = Path.Combine(stateDir, "jwt-secret.txt");

    string generated = File.Exists(secretFile) ? File.ReadAllText(secretFile).Trim() : "";
    if (string.IsNullOrWhiteSpace(generated))
    {
        generated = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
        File.WriteAllText(secretFile, generated);
        Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Generated new JWT secret at {secretFile}");
    }
    builder.Configuration["JWT:Secret"] = generated;
}

var adminEmail = Environment.GetEnvironmentVariable("ADMIN_EMAIL");
if (!string.IsNullOrEmpty(adminEmail)) builder.Configuration["Admin:Email"] = adminEmail;

var adminPass = Environment.GetEnvironmentVariable("ADMIN_PASSWORD");
if (!string.IsNullOrEmpty(adminPass)) builder.Configuration["Admin:Password"] = adminPass;

// Note: User Secrets are intentionally omitted to prevent startup hangs in Docker

// Ensure HTTP-only binding in Docker (no HTTPS certificate available)
var isDocker = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOTNET_RUNNING_IN_CONTAINER")) ||
               !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DB_HOST"));
if (isDocker && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("ASPNETCORE_URLS")))
{
    builder.WebHost.UseUrls("http://+:8080");
}

Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Builder created");

// Configure Kestrel limits for large uploads (1GB)
builder.WebHost.ConfigureKestrel(options =>
{
    options.Limits.MaxRequestBodySize = 1024L * 1024 * 1024; // 1 GB
});

// Configure Form Options for large multipart uploads
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = 1024L * 1024 * 1024; // 1 GB
});

// Check if running in test environment (needed for service registration decisions)
// We check configuration, environment name, and the entry assembly (testhost)
var entryAssembly = Assembly.GetEntryAssembly()?.GetName().Name;
var isTestEnvironment = builder.Configuration.GetValue<bool>("AppSettings:IsTestEnvironment", false) ||
                       builder.Environment.IsEnvironment("Test") ||
                       entryAssembly == "testhost" ||
                       entryAssembly == "vstest.console";

if (isTestEnvironment)
{
    // Ensure the flag is also in configuration for any downstream consumers
    builder.Configuration["AppSettings:IsTestEnvironment"] = "true";
}

// Build connection string from environment variables if available (Docker), otherwise use config
var dbHost = Environment.GetEnvironmentVariable("DB_HOST");
var isLocalDebug = string.IsNullOrEmpty(dbHost);

if (isLocalDebug)
{
    dbHost = "localhost";
}

var dbPort = Environment.GetEnvironmentVariable("DB_PORT") 
    ?? Environment.GetEnvironmentVariable("POSTGRES_PORT") 
    ?? "5432";
    
var dbName = Environment.GetEnvironmentVariable("DB_NAME") ?? "mangareader";
var dbUser = Environment.GetEnvironmentVariable("DB_USER")
    ?? (builder.Environment.IsProduction() ? throw new InvalidOperationException("DB_USER environment variable is required in production") : "mangauser");
var dbPassword = Environment.GetEnvironmentVariable("DB_PASSWORD")
    ?? (builder.Environment.IsProduction() ? throw new InvalidOperationException("DB_PASSWORD environment variable is required in production") : "mangapassword");

var connectionString = $"Host={dbHost};Port={dbPort};Database={dbName};Username={dbUser};Password={dbPassword}";

// Override file paths from environment variables if available (Docker/Linux)
var mangaFolderDirectory = Environment.GetEnvironmentVariable("MANGA_FOLDER_DIRECTORY") 
    ?? Environment.GetEnvironmentVariable("MANGA_FOLDER_HOST_PATH");
var thumbnailDirectory = Environment.GetEnvironmentVariable("THUMBNAIL_DIRECTORY") 
    ?? Environment.GetEnvironmentVariable("THUMBNAIL_HOST_PATH");

if (!string.IsNullOrEmpty(mangaFolderDirectory))
{
    builder.Configuration["FileProcessingService:MangaFolderDirectory"] = mangaFolderDirectory;
    builder.Configuration["TimedMangaFileWatcherSettings:MangaFolderDirectory"] = mangaFolderDirectory;
}

if (!string.IsNullOrEmpty(thumbnailDirectory))
{
    builder.Configuration["FileProcessingService:ThumbnailDirectory"] = thumbnailDirectory;
}

// Add services to the container.
// Add Hangfire services
// Hangfire services will be added later after isTestEnvironment check

// Add SignalR
builder.Services.AddSignalR();

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
        options.JsonSerializerOptions.DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull;
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
    });

// Learn more about configuring OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();

// Log the available routes
builder.Services.AddLogging(logging =>
{
    logging.AddConsole();
    logging.AddDebug();
});
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
});
builder.Services.AddMemoryCache();

// Configure CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        if (builder.Environment.IsDevelopment())
        {
            // In development, be permissive
            policy.AllowAnyOrigin()
                  .AllowAnyMethod()
                  .AllowAnyHeader();
        }
        else
        {
            // In production, be restrictive
            var allowedOrigins = builder.Configuration.GetSection("CORS:AllowedOrigins").Get<string[]>() ?? [];
            var allowedMethods = CorsSecurityExtensions.GetAllowedMethods(builder.Configuration);
            var allowedHeaders = CorsSecurityExtensions.GetAllowedHeaders(builder.Configuration);
            policy.WithOrigins(allowedOrigins)
                  .WithMethods(allowedMethods)
                  .WithHeaders(allowedHeaders)
                  .AllowCredentials();
        }
    });
});

// Configure Forwarded Headers for Nginx/Cloudflare (Reverse Proxy Support)
builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor |
                               Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;

    // Trust all proxies since we are inside a private Docker network
    // This is safe because the API port is not exposed to the public internet
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

// Configure NSwag for OpenAPI documentation and TypeScript client generation
builder.Services.AddNSwagDocumentation();

// Add configuration
builder.Services.Configure<MangaDirectoryWatcherOptions>(
    builder.Configuration.GetSection("MangaDirectoryWatcher"));

// Ensure we don't have duplicate extensions that match the same files
builder.Services.PostConfigure<MangaDirectoryWatcherOptions>(options =>
{
    // Make sure all extensions start with a dot
    for (int i = 0; i < options.SupportedExtensions.Count; i++)
    {
        if (!options.SupportedExtensions[i].StartsWith('.'))
        {
            options.SupportedExtensions[i] = "." + options.SupportedExtensions[i];
        }
    }
});

// Log the configured extensions after the app is built
builder.Services.AddTransient<IStartupFilter, LogConfigurationStartupFilter>();

// Add distributed cache
// Check if we should use real infrastructure even in test environment
var useRealInfrastructure = builder.Configuration.GetValue<bool>("AppSettings:UseRealInfrastructure", false);

if (!isTestEnvironment || useRealInfrastructure)
{
    var redisHost = isLocalDebug ? "localhost" : "redis";
    var redisPort = Environment.GetEnvironmentVariable("REDIS_PORT") ?? "6379";
    var redisConnectionString = isLocalDebug ? $"{redisHost}:{redisPort},allowAdmin=true" : (builder.Configuration.GetConnectionString("Redis") ?? $"{redisHost}:{redisPort},allowAdmin=true");
    try
    {
        // Use a lazy factory so we don't block startup if Redis isn't ready yet.
        // The connection will be attempted only when IConnectionMultiplexer is first injected/used.
        builder.Services.AddSingleton<IConnectionMultiplexer>(sp =>
        {
            var redisLogger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Redis");
            var configuration = ConfigurationOptions.Parse(redisConnectionString);
            configuration.AbortOnConnectFail = false; // Don't crash if Redis is down
            var multiplexer = ConnectionMultiplexer.Connect(configuration);

            if (!multiplexer.IsConnected)
            {
                redisLogger.LogWarning(
                    "Redis connection established but not connected. Redis is unavailable at {ConnectionString}. Caching will degrade gracefully",
                    redisConnectionString);
            }
            else
            {
                redisLogger.LogInformation("Redis connected successfully at {ConnectionString}", redisConnectionString);
            }

            return multiplexer;
        });

        builder.Services.AddStackExchangeRedisCache(options =>
        {
            options.Configuration = redisConnectionString;
            options.InstanceName = "MangaReader_";
        });
    }
    catch (Exception ex)
    {
        // In development, we might not have Redis, but we don't want to crash the whole app
        // if it's not strictly required for startup. Falling back to in-memory cache.
        using var loggerFactory = LoggerFactory.Create(b => b.AddConsole());
        var startupLogger = loggerFactory.CreateLogger("Redis");
        startupLogger.LogWarning(ex, "Could not configure Redis at {ConnectionString}. Falling back to in-memory distributed cache", redisConnectionString);
        builder.Services.AddDistributedMemoryCache();
    }
}
else
{
    // In tests, we'll let the test setup provide the cache
    builder.Services.AddDistributedMemoryCache();
}

// Add MassTransit
builder.Services.AddMassTransit(x =>
{
    x.AddConsumer<CreateBackupConsumer>();
    x.AddConsumer<RestoreBackupConsumer>();
    x.AddConsumer<ImportOldBackupConsumer>();
    x.AddConsumer<ScanDirectoryConsumer>();
    x.AddConsumer<ProcessMangaFileConsumer>();
    x.AddConsumer<ProcessMangaThumbnailConsumer>();
    x.AddConsumer<ProcessMangaMetadataConsumer>();
    x.AddConsumer<ProcessMangaBatchConsumer>();

    // Maintenance consumers
    x.AddConsumer<ProcessFileDeletedConsumer>();
    x.AddConsumer<RunHealthCheckConsumer>();
    x.AddConsumer<CleanOrphanedMangaConsumer>();
    x.AddConsumer<RepairCategoriesConsumer>();
    x.AddConsumer<PruneOrphanThumbnailsConsumer>();
    x.AddConsumer<BulkDeleteMangaConsumer>();
    x.AddConsumer<BulkDeleteCategoriesConsumer>();

    // Add performance observer
    x.AddConsumeObserver<QueuePerformanceObserver>();

    // Add job history observer
    x.AddConsumeObserver<JobHistoryObserver>();

    if (!isTestEnvironment || useRealInfrastructure)
    {
        x.UsingRabbitMq((context, cfg) =>
        {
            var rabbitHost = isLocalDebug ? "localhost" : (builder.Configuration["RabbitMQ:Host"] ?? "rabbitmq");
            var rabbitPortStr = Environment.GetEnvironmentVariable("RABBITMQ_PORT");
            var rabbitPort = !string.IsNullOrEmpty(rabbitPortStr) && ushort.TryParse(rabbitPortStr, out var parsedPort)
                ? parsedPort
                : builder.Configuration.GetValue<ushort>("RabbitMQ:Port", 5672);
            var rabbitUser = Environment.GetEnvironmentVariable("RABBITMQ_USER") 
                ?? builder.Configuration["RabbitMQ:Username"];
            if (rabbitUser == "<Set_In_Environment_Variables>") rabbitUser = null;
            rabbitUser ??= builder.Environment.IsProduction() ? throw new InvalidOperationException("RabbitMQ:Username configuration is required in production") : "mangauser";

            var rabbitPass = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") 
                ?? builder.Configuration["RabbitMQ:Password"];
            if (rabbitPass == "<Set_In_Environment_Variables>") rabbitPass = null;
            rabbitPass ??= builder.Environment.IsProduction() ? throw new InvalidOperationException("RabbitMQ:Password configuration is required in production") : "mangapassword";

            cfg.Host(rabbitHost, rabbitPort, "/", h =>
            {
                h.Username(rabbitUser);
                h.Password(rabbitPass);
            });

            // Read queue settings from SystemConfig (falls back to defaults if not yet seeded)
            var configService = context.GetService<ISystemConfigService>();
            cfg.PrefetchCount = configService?.GetValue("Queue.PrefetchCount", 8) ?? 8;
            cfg.ConcurrentMessageLimit = configService?.GetValue("Queue.ConcurrentMessageLimit", 4) ?? 4;

            // Retry policy for transient failures (DB timeouts, network issues)
            var retryCount = configService?.GetValue("Queue.RetryCount", 3) ?? 3;
            var retryInitialDelay = TimeSpan.FromSeconds(configService?.GetValue("Queue.RetryInitialDelaySeconds", 1) ?? 1);
            var retryIncrementalDelay = TimeSpan.FromSeconds(configService?.GetValue("Queue.RetryIncrementalDelaySeconds", 2) ?? 2);
            cfg.UseMessageRetry(r =>
            {
                r.Incremental(retryCount, retryInitialDelay, retryIncrementalDelay);
                r.Handle<Microsoft.EntityFrameworkCore.DbUpdateException>();
                r.Handle<TimeoutException>();
                r.Handle<System.IO.IOException>();
                r.Handle<Npgsql.NpgsqlException>();
                r.Ignore<FileNotFoundException>();
                r.Ignore<InvalidDataException>();
                r.Ignore<InvalidOperationException>();
            });

            // Use default endpoint names but configure limits per consumer
            cfg.ConfigureEndpoints(context);
        });
    }
    else
    {
        // In tests, we'll use the memory transport or let the test override cfg.Host
        x.UsingInMemory((context, cfg) =>
            {
                // Optimization for high throughput file processing
                cfg.PrefetchCount = 64;

                // Retry policy for transient failures
                cfg.UseMessageRetry(r =>
                {
                    r.Incremental(3, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
                    r.Handle<Microsoft.EntityFrameworkCore.DbUpdateException>();
                    r.Handle<TimeoutException>();
                    r.Handle<System.IO.IOException>();
                    r.Handle<Npgsql.NpgsqlException>();
                    r.Ignore<FileNotFoundException>();
                    r.Ignore<InvalidDataException>();
                    r.Ignore<InvalidOperationException>();
                });

                cfg.ConfigureEndpoints(context);
            });
    }
});

// Add RabbitMQ Management Service
builder.Services.AddHttpClient<IRabbitMQService, RabbitMQService>(client =>
{
    var rabbitHost = isLocalDebug ? "localhost" : (builder.Configuration["RabbitMQ:Host"] ?? "rabbitmq");
    var managementPort = isLocalDebug ? "15672" : (builder.Configuration["RabbitMQ:ManagementPort"] ?? "15672");
    client.BaseAddress = new Uri($"http://{rabbitHost}:{managementPort}/api/");

    var rabbitUser = Environment.GetEnvironmentVariable("RABBITMQ_USER") ?? builder.Configuration["RabbitMQ:Username"] ?? "guest";
    if (rabbitUser == "<Set_In_Environment_Variables>") rabbitUser = "guest";
    
    var rabbitPass = Environment.GetEnvironmentVariable("RABBITMQ_PASSWORD") ?? builder.Configuration["RabbitMQ:Password"] ?? "guest";
    if (rabbitPass == "<Set_In_Environment_Variables>") rabbitPass = "guest";
    var authString = System.Convert.ToBase64String(System.Text.Encoding.ASCII.GetBytes($"{rabbitUser}:{rabbitPass}"));
    client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", authString);
});

// Add custom performance tracking
builder.Services.AddSingleton<IPerformanceMetricsService, PerformanceMetricsService>();
builder.Services.AddSingleton<QueuePerformanceObserver>();
builder.Services.AddSingleton<JobHistoryObserver>();
builder.Services.AddSingleton<IJobHistoryService, JobHistoryService>();

builder.Services.AddSingleton<DatabasePerformanceInterceptor>();


// Register DbContextOptions as Singleton to satisfy IDbContextFactory (which is Singleton)
builder.Services.AddSingleton<DbContextOptions<AppDbContext>>(sp =>
{
    var interceptor = sp.GetRequiredService<DatabasePerformanceInterceptor>();
    var optionsBuilder = new DbContextOptionsBuilder<AppDbContext>();

    optionsBuilder.UseNpgsql(connectionString,
        npgsqlOptions => npgsqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(30),
            errorCodesToAdd: null));

    optionsBuilder.AddInterceptors(interceptor);

    if (builder.Environment.IsDevelopment())
    {
        optionsBuilder.EnableDetailedErrors();
        optionsBuilder.EnableSensitiveDataLogging();
    }

    return optionsBuilder.Options;
});

// Add database context (uses the registered Singleton options)
builder.Services.AddDbContext<AppDbContext>();

// Add database context factory (uses the registered Singleton options)
builder.Services.AddDbContextFactory<AppDbContext>();

// Add database initializer
builder.Services.AddScoped<IDatabaseInitializer, DatabaseInitializer>();


// Add database query service
builder.Services.AddScoped(typeof(IDatabaseQuery<>), typeof(DatabaseQuery<>));

// Add cache service
builder.Services.AddSingleton<ICacheService, CacheService>();

// Add repositories
builder.Services.AddScoped<IMangaRepository, MangaRepository>();
builder.Services.AddScoped<IFavoriteRepository, FavoriteRepository>();
builder.Services.AddScoped<IReadingProgressRepository, ReadingProgressRepository>();
builder.Services.AddScoped<IMangaSourceRepository, MangaSourceRepository>();
builder.Services.AddScoped<IChapterGroupRepository, ChapterGroupRepository>();
builder.Services.AddScoped<IUserManagementRepository, UserManagementRepository>();
builder.Services.AddScoped<IMaintenanceRepository, MaintenanceRepository>();
builder.Services.AddScoped<ISystemConfigRepository, SystemConfigRepository>();

// Add relationship handler
builder.Services.AddScoped<IMangaRelationshipHandler, MangaRelationshipHandler>();

// Add services
builder.Services.AddScoped<IFileProcessingHelper, FileProcessingHelper>();
builder.Services.AddScoped<IFileProcessingService, FileProcessingService>();
builder.Services.AddScoped<IMangaMetadataReader, MangaMetadataReader>();
builder.Services.AddScoped<IArchiveService, ArchiveService>();
builder.Services.AddScoped<IMangaFileScanner, MangaFileScanner>();
builder.Services.AddScoped<IMangaApiMetadataService, MangaApiMetadataService>();
builder.Services.AddScoped<MangaApiProcessingService>();
builder.Services.AddHttpClient<MangaApiMetadataService>();
builder.Services.AddSingleton<IRateLimiterService, RateLimiterService>(); // Add Rate Limiter Service
builder.Services.AddScoped<IJwtService, JwtService>();
builder.Services.AddScoped<IBackupService, BackupService>();

// Add High-Performance Reader Services
builder.Services.AddSingleton(_ =>
{
    var manager = new Microsoft.IO.RecyclableMemoryStreamManager(
        new Microsoft.IO.RecyclableMemoryStreamManager.Options
        {
            BlockSize = 128 * 1024,              // 128KB blocks
            LargeBufferMultiple = 1024 * 1024,    // 1MB large buffer multiple
            MaximumBufferSize = 16 * 1024 * 1024, // 16MB max single buffer
            MaximumSmallPoolFreeBytes = 16 * 1024 * 1024, // 16MB max pooled small buffers
            MaximumLargePoolFreeBytes = 32 * 1024 * 1024  // 32MB max pooled large buffers
        });
    return manager;
});
builder.Services.AddSingleton<IArchivePool, ArchivePool>();
builder.Services.AddScoped<IMangaPageService, MangaPageService>();

// Only register the MangaDirectoryWatcherService as a hosted service if auto-scan is not disabled
var disableAutoScan = builder.Configuration.GetValue<bool>("AppSettings:DisableAutoScan", false);

// Always register the service itself so it's available for tests and manual control
builder.Services.AddSingleton<MangaDirectoryWatcherService>();
builder.Services.AddSingleton<IScanStateService, ScanStateService>();
builder.Services.AddSingleton<IPendingJobService, PendingJobService>();
builder.Services.AddSingleton<ISystemConfigService, SystemConfigService>();
builder.Services.AddSingleton<SystemConfigSeederService>(); // Called manually after DB init, not as IHostedService
builder.Services.AddSingleton<IMetadataSessionService, MetadataSessionService>();

// Add maintenance job scheduler
builder.Services.AddScoped<IMaintenanceJobScheduler, MaintenanceJobScheduler>();
if (!isTestEnvironment)
{
    builder.Services.AddHostedService<PendingJobReplayService>();
}

// Configure FileProcessingOptions for maintenance repository
builder.Services.Configure<MangaReaderV3API.Data.Repositories.FileProcessingOptions>(
    builder.Configuration.GetSection("FileProcessingService"));

// Only add it as a hosted service if auto-scan is not disabled AND not in test environment
if (!disableAutoScan && !isTestEnvironment)
{
    builder.Services.AddHostedService(sp => sp.GetRequiredService<MangaDirectoryWatcherService>());
}

builder.Services.AddScoped<MangaReaderAPI.Controllers.MangaDirectoryWatcherController>();

// Add Hangfire services (skip in test environment)
if (!isTestEnvironment)
{
    builder.Services.AddHangfire(configuration => configuration
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(options =>
            options.UseNpgsqlConnection(connectionString)));

    // Add the processing server as IHostedService
    builder.Services.AddHangfireServer();
}
else
{
    // In Test environment, register a null implementation to satisfy MangaRepository dependency
    builder.Services.AddSingleton<Hangfire.IBackgroundJobClient>(sp => null!);
}

// Add Identity services (always add them, but with different configurations based on environment)
builder.Services.AddIdentity<User, IdentityRole>(options =>
{
    // Configure identity options here
    options.Password.RequiredLength = 12;
    options.Password.RequireDigit = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireNonAlphanumeric = !isTestEnvironment; // Simplified for tests

    options.User.RequireUniqueEmail = true;

    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
})
.AddEntityFrameworkStores<AppDbContext>()
.AddDefaultTokenProviders();

// Override lockout duration from SystemConfig (PostConfigure runs after AddIdentity's Configure).
// Resolves at first IOptions<IdentityOptions> use, which is after the config seeder has populated the cache.
builder.Services.AddSingleton<IPostConfigureOptions<IdentityOptions>>(sp =>
    new PostConfigureOptions<IdentityOptions>(null, options =>
    {
        var configService = sp.GetService<ISystemConfigService>();
        if (configService != null)
        {
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(
                configService.GetValue("Security.LockoutDurationMinutes", 15));
        }
    }));

// Configure JWT authentication
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.SaveToken = true;
    options.RequireHttpsMetadata = JwtSecurityExtensions.ShouldRequireHttpsMetadata(builder.Environment, isTestEnvironment);
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ClockSkew = TimeSpan.FromSeconds(30),

        ValidAudience = builder.Configuration["JWT:ValidAudience"],
        ValidIssuer = builder.Configuration["JWT:ValidIssuer"],
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(builder.Configuration["JWT:Secret"]!)
        )
    };
    // SignalR sends JWT via query string since WebSockets can't use Authorization headers
    options.Events = new Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken = context.Request.Query["access_token"];
            var path = context.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/api/hub"))
            {
                context.Token = accessToken;
            }
            return Task.CompletedTask;
        }
    };
});

Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Services registered. Building app...");
var app = builder.Build();
Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] App built.");


// Configure the HTTP request pipeline.
app.UseResponseCompression();
app.UseForwardedHeaders(); // Must be before UseHsts and UseHttpsRedirection
app.UseGlobalExceptionHandling();
var exposeApiDocs = NSwagExtensions.ShouldExposeApiDocs(app.Environment, app.Configuration);

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
    app.UseHttpsRedirection(); // Only redirect to HTTPS in production
}

if (exposeApiDocs)
{
    app.UseNSwagDocumentation();
}

// Add performance tracking middleware
app.UseMiddleware<PerformanceTrackingMiddleware>();

// Enable serving static files
app.UseStaticFiles();

// Generate TypeScript client after middleware setup is complete
// We do this in a task to avoid blocking startup
// Generate TypeScript client after the app has fully started (skip in test environment)
if (!isTestEnvironment && exposeApiDocs)
{
    app.Lifetime.ApplicationStarted.Register(() =>
    {
        Task.Run(async () =>
        {
            try
            {
                // Give the server a moment to be ready to accept requests
                await Task.Delay(1000);

                // Generate the TypeScript client
                await app.GenerateTypeScriptClientAsync();
            }
            catch (Exception ex)
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogError(ex, "Error generating TypeScript client in background task");
            }
        });
    });
}

// Initialize the database if auto-migration is not disabled
if ((!app.Environment.IsProduction() || builder.Configuration.GetValue<bool>("Database:ApplyMigrationsAtStartup", false))
    && !builder.Configuration.GetValue<bool>("AppSettings:DisableAutoMigration", false))
{
    Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Starting Database Initialization...");
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    try
    {
        var databaseInitializer = services.GetRequiredService<IDatabaseInitializer>();

        // Check if we can connect to the database
        Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Checking Database Connection...");
        var canConnect = await Policy
            .Handle<Exception>()
            .WaitAndRetryAsync(
                retryCount: 10,
                sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Min(Math.Pow(2, retryAttempt), 60)),
                onRetry: (exception, timeSpan, retryCount, context) =>
                {
                    var logger = services.GetRequiredService<ILogger<Program>>();
                    logger.LogWarning(
                        exception,
                        "Database connection attempt {RetryCount} failed. Retrying in {RetryTimeSpan}...",
                        retryCount,
                        timeSpan);
                })
            .ExecuteAsync(async () => await databaseInitializer.CanConnectAsync());

        if (canConnect)
        {
            Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Connected to Database. Initializing...");
            await databaseInitializer.InitializeDatabaseAsync();
            Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Database Initialized.");

            // Log pending migrations if any
            var pendingMigrations = await databaseInitializer.GetPendingMigrationsAsync();
            if (pendingMigrations.Any())
            {
                services.GetRequiredService<ILogger<Program>>().LogWarning("There are still pending migrations: {Migrations}",
                    string.Join(", ", pendingMigrations));
            }


            // Initialize admin user (needed for E2E tests)
            var userManager = services.GetRequiredService<UserManager<User>>();
            var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();
            var configuration = services.GetRequiredService<IConfiguration>();
            var environment = services.GetRequiredService<IHostEnvironment>();

            var logger = services.GetRequiredService<ILogger<Program>>();
            logger.LogInformation("Ensuring admin user is created...");
            await AdminUserInitializer.EnsureAdminUserCreated(userManager, roleManager, configuration, environment);
        }
        else
        {
            var logger = services.GetRequiredService<ILogger<Program>>();
            logger.LogError("Could not connect to the database after multiple attempts. Migrations were not applied.");
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while initializing the database.");
    }
}

// Seed system config defaults (runs independently of migration gate for prod with external migrators)
try
{
    Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] Seeding system config...");
    var configSeeder = app.Services.GetRequiredService<SystemConfigSeederService>();
    await Policy
        .Handle<Exception>()
        .WaitAndRetryAsync(
            retryCount: 5,
            sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Min(Math.Pow(2, retryAttempt), 15)),
            onRetry: (exception, timeSpan, retryCount, context) =>
            {
                var logger = app.Services.GetRequiredService<ILogger<Program>>();
                logger.LogWarning(
                    exception,
                    "System config seeding attempt {RetryCount} failed. Retrying in {RetryTimeSpan}...",
                    retryCount,
                    timeSpan);
            })
        .ExecuteAsync(async () => await configSeeder.SeedAsync(CancellationToken.None));

    Console.WriteLine($"[{DateTime.UtcNow:HH:mm:ss.fff}] System config seeding completed.");
}
catch (Exception ex)
{
    // Gracefully handle missing SystemConfig table (migrations not yet applied)
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.LogWarning(ex, "System config seeding skipped — table may not exist yet. Config will use defaults until migrations are applied.");
}

// Enable CORS
app.UseCors("AllowFrontend");

// Add authentication middleware
app.UseAuthentication();
app.UseAuthorization();

// Hangfire Dashboard - Allow open access in Development, require auth in Production (skip in test environment)
if (!isTestEnvironment)
{
    app.UseHangfireDashboard("/hangfire", new Hangfire.DashboardOptions
    {
        Authorization = app.Environment.IsDevelopment()
            ? [] // No auth in dev
            : [new HangfireDashboardAuthorizationFilter()]
    });
}

// Configure Recurring Jobs (skip in test environment)
if (!isTestEnvironment)
{
    using var scope = app.Services.CreateScope();
    var recurringJobManager = scope.ServiceProvider.GetRequiredService<IRecurringJobManager>();
    var sysConfig = app.Services.GetRequiredService<ISystemConfigService>();

    // Periodically scan directories for new manga
    var watcherOptions = scope.ServiceProvider.GetRequiredService<IOptions<MangaDirectoryWatcherOptions>>().Value;
    var scanCron = watcherOptions.ScanIntervalMinutes >= 60
        ? Cron.Hourly(0)  // Run at minute 0 of every hour
        : Cron.MinuteInterval(watcherOptions.ScanIntervalMinutes);
    recurringJobManager.AddOrUpdate<MangaDirectoryWatcherService>(
        "directory-scan",
        service => service.ScanAllDirectoriesAsync(CancellationToken.None),
        scanCron);

    // Weekly health check
    var healthCheckCron = ValidateCronExpression(
        sysConfig.GetValue("Hangfire.WeeklyHealthCheckCron", "0 3 * * 0"),
        "0 3 * * 0", "Hangfire.WeeklyHealthCheckCron", app.Logger);
    recurringJobManager.AddOrUpdate<IMaintenanceJobScheduler>(
        "weekly-health-check",
        scheduler => scheduler.RunScheduledHealthCheck(),
        healthCheckCron);

    // Daily orphan check
    var orphanCheckCron = ValidateCronExpression(
        sysConfig.GetValue("Hangfire.DailyOrphanCheckCron", "0 4 * * *"),
        "0 4 * * *", "Hangfire.DailyOrphanCheckCron", app.Logger);
    recurringJobManager.AddOrUpdate<IMaintenanceJobScheduler>(
        "daily-orphan-check",
        scheduler => scheduler.RunScheduledOrphanCheck(),
        orphanCheckCron);

    // Daily job history purge
    var jobHistoryRetentionDays = sysConfig.GetValue("Hangfire.JobHistoryRetentionDays", 90);
    recurringJobManager.AddOrUpdate<IJobHistoryService>(
        "purge-old-job-history",
        service => service.PurgeOldJobHistoryAsync(jobHistoryRetentionDays),
        "0 3 * * *");

    // Mark stale jobs
    var staleJobTimeoutMinutes = sysConfig.GetValue("Hangfire.StaleJobTimeoutMinutes", 60);
    var staleJobCheckMinutes = sysConfig.GetValue("Hangfire.StaleJobCheckIntervalMinutes", 15);
    var staleJobCron = ValidateCronExpression(
        $"*/{staleJobCheckMinutes} * * * *",
        "*/15 * * * *", "Hangfire.StaleJobCheckIntervalMinutes", app.Logger);
    recurringJobManager.AddOrUpdate<IPendingJobService>(
        "mark-stale-jobs",
        service => service.MarkStaleJobsAsync(TimeSpan.FromMinutes(staleJobTimeoutMinutes)),
        staleJobCron);
}

app.MapControllers();
app.MapHub<MangaReaderAPI.Hubs.NotificationHub>("/api/hub/notifications");

// Log the available routes
app.Logger.LogInformation("Available routes:");
app.Logger.LogInformation("- API Documentation: {Url}", "/api-docs");
app.Logger.LogInformation("- ReDoc UI: {Url}", "/api-docs/redoc");
app.Logger.LogInformation("- OpenAPI JSON: {Url}", "/api-docs/v1/swagger.json");
app.Logger.LogInformation("- TypeScript Client Instructions: {Url}", "/api/TypeScriptClient/instructions");
app.Logger.LogInformation("- TypeScript Client Download: {Url}", "/api/TypeScriptClient/download");
app.Logger.LogInformation("- TypeScript Client Demo: {Url}", "/ts-client-demo.html");

app.Run();

static string ValidateCronExpression(string cronExpression, string defaultCron, string configKey, ILogger logger)
{
    try
    {
        Cronos.CronExpression.Parse(cronExpression);
        return cronExpression;
    }
    catch
    {
        logger.LogWarning("Invalid cron expression '{Cron}' for config key '{ConfigKey}', using default '{Default}'",
            cronExpression, configKey, defaultCron);
        return defaultCron;
    }
}

public partial class Program { }

namespace MangaReaderAPI
{
    // Add a startup filter to log configuration
    public partial class LogConfigurationStartupFilter(IOptions<MangaDirectoryWatcherOptions> options, ILogger<LogConfigurationStartupFilter> logger) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                LogConfiguredExtensions(logger, string.Join(", ", options.Value.SupportedExtensions));
                next(app);
            };
        }

        [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Configured manga extensions: {Extensions}")]
        static partial void LogConfiguredExtensions(ILogger logger, string extensions);
    }
}
