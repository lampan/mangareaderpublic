using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Repositories;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Xunit;

namespace Test.Services;

[Trait("Category", "Unit")]
public class SystemConfigServiceTests
{
    private readonly Mock<ISystemConfigRepository> _repoMock;
    private readonly SystemConfigService _service;

    public SystemConfigServiceTests()
    {
        _repoMock = new Mock<ISystemConfigRepository>();

        var serviceCollection = new ServiceCollection();
        serviceCollection.AddScoped(_ => _repoMock.Object);
        serviceCollection.AddSingleton<ISystemConfigService>(sp => new SystemConfigService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Mock.Of<ILogger<SystemConfigService>>()));
        var serviceProvider = serviceCollection.BuildServiceProvider();

        _service = (SystemConfigService)serviceProvider.GetRequiredService<ISystemConfigService>();
    }

    [Fact]
    public async Task GetValue_ReturnsDefault_WhenKeyNotFound()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([]);
        await _service.RefreshCacheAsync();

        var result = _service.GetValue("NonExistent.Key", 42);
        Assert.Equal(42, result);
    }

    [Fact]
    public async Task GetValue_ReturnsCorrectInt()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync(
        [
            new SystemConfig { Key = "Test.IntValue", Value = "100", DataType = "Int", Category = "Test", Description = "Test" }
        ]);
        await _service.RefreshCacheAsync();

        var result = _service.GetValue("Test.IntValue", 0);
        Assert.Equal(100, result);
    }

    [Fact]
    public async Task GetValue_ReturnsCorrectBool()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync(
        [
            new SystemConfig { Key = "Test.BoolValue", Value = "true", DataType = "Bool", Category = "Test", Description = "Test" }
        ]);
        await _service.RefreshCacheAsync();

        var result = _service.GetValue("Test.BoolValue", false);
        Assert.True(result);
    }

    [Fact]
    public async Task GetValue_ReturnsCorrectString()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync(
        [
            new SystemConfig { Key = "Test.StringValue", Value = "hello", DataType = "String", Category = "Test", Description = "Test" }
        ]);
        await _service.RefreshCacheAsync();

        var result = _service.GetValue("Test.StringValue", "default");
        Assert.Equal("hello", result);
    }

    [Fact]
    public async Task SetValue_UpdatesCacheAndCreatesAudit()
    {
        var config = new SystemConfig
        {
            Key = "Test.Key",
            Value = "old",
            DataType = "String",
            Category = "Test",
            Description = "Test"
        };

        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([config]);
        _repoMock.Setup(r => r.GetByKeyAsync("Test.Key")).ReturnsAsync(config);
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<SystemConfig>())).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.CreateAuditAsync(It.IsAny<SystemConfigAudit>())).Returns(Task.CompletedTask);

        await _service.RefreshCacheAsync();
        await _service.SetValueAsync("Test.Key", "new", "admin-user", "Testing");

        Assert.Equal("new", _service.GetValue("Test.Key", "default"));
        _repoMock.Verify(r => r.CreateAuditAsync(It.Is<SystemConfigAudit>(a =>
            a.Key == "Test.Key" && a.OldValue == "old" && a.NewValue == "new" && a.ChangedBy == "admin-user")), Times.Once);
    }

    [Fact]
    public async Task SetValue_ThrowsForMissingKey()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([]);
        _repoMock.Setup(r => r.GetByKeyAsync("Missing.Key")).ReturnsAsync((SystemConfig?)null);
        await _service.RefreshCacheAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            _service.SetValueAsync("Missing.Key", "value", "admin"));
    }

    [Fact]
    public void ValidateValue_RejectsInvalidInt()
    {
        var (isValid, error) = _service.ValidateValue("Test", "not-a-number", "Int", null);
        Assert.False(isValid);
        Assert.Contains("integer", error!);
    }

    [Fact]
    public void ValidateValue_RejectsOutOfRangeInt()
    {
        var (isValid, error) = _service.ValidateValue("Test", "500", "Int", """{"min":1,"max":200}""");
        Assert.False(isValid);
        Assert.Contains("200", error!);
    }

    [Fact]
    public void ValidateValue_AcceptsValidInt()
    {
        var (isValid, _) = _service.ValidateValue("Test", "100", "Int", """{"min":1,"max":200}""");
        Assert.True(isValid);
    }

    [Fact]
    public void ValidateValue_RejectsInvalidBool()
    {
        var (isValid, error) = _service.ValidateValue("Test", "maybe", "Bool", null);
        Assert.False(isValid);
        Assert.Contains("true", error!);
    }

    [Fact]
    public void ValidateValue_RejectsInvalidCron()
    {
        var (isValid, error) = _service.ValidateValue("Test", "not-cron", "Cron", null);
        Assert.False(isValid);
        Assert.Contains("Invalid cron", error!);
    }

    [Fact]
    public void ValidateValue_RejectsGarbageCronWithCorrectPartCount()
    {
        // 5 parts but nonsense — previously accepted by part-count-only check
        var (isValid, error) = _service.ValidateValue("Test", "foo bar baz qux quux", "Cron", null);
        Assert.False(isValid);
        Assert.Contains("Invalid cron", error!);
    }

    [Fact]
    public void ValidateValue_AcceptsValidCron()
    {
        var (isValid, _) = _service.ValidateValue("Test", "0 3 * * 0", "Cron", null);
        Assert.True(isValid);
    }

    [Fact]
    public void ValidateValue_AcceptsValidSixPartCron()
    {
        // 6-part cron with seconds field
        var (isValid, _) = _service.ValidateValue("Test", "0 0 3 * * 0", "Cron", null);
        Assert.True(isValid);
    }

    [Fact]
    public async Task BatchUpdate_HandlesPartialFailures()
    {
        var goodConfig = new SystemConfig
        {
            Key = "Good.Key",
            Value = "old",
            DataType = "String",
            Category = "Test",
            Description = "Test"
        };

        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([goodConfig]);
        _repoMock.Setup(r => r.GetByKeyAsync("Good.Key")).ReturnsAsync(goodConfig);
        _repoMock.Setup(r => r.GetByKeyAsync("Bad.Key")).ReturnsAsync((SystemConfig?)null);
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<SystemConfig>())).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.CreateAuditAsync(It.IsAny<SystemConfigAudit>())).Returns(Task.CompletedTask);

        await _service.RefreshCacheAsync();

        var updates = new List<MangaReaderAPI.Data.Models.DTO.UpdateSystemConfigRequest>
        {
            new() { Key = "Good.Key", Value = "new" },
            new() { Key = "Bad.Key", Value = "whatever" }
        };

        var (updated, errors) = await _service.BatchUpdateAsync(updates, "admin");

        Assert.Equal(1, updated);
        Assert.Single(errors);
        Assert.Contains("Bad.Key", errors[0]);
    }

    [Fact]
    public async Task ResetToDefault_ResetsValueAndCreatesAudit()
    {
        var config = new SystemConfig
        {
            Key = "Test.Key",
            Value = "custom",
            DefaultValue = "default-val",
            DataType = "String",
            Category = "Test",
            Description = "Test"
        };

        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([config]);
        _repoMock.Setup(r => r.GetByKeyAsync("Test.Key")).ReturnsAsync(config);
        _repoMock.Setup(r => r.UpdateAsync(It.IsAny<SystemConfig>())).Returns(Task.CompletedTask);
        _repoMock.Setup(r => r.CreateAuditAsync(It.IsAny<SystemConfigAudit>())).Returns(Task.CompletedTask);

        await _service.RefreshCacheAsync();
        await _service.ResetToDefaultAsync("Test.Key", "admin");

        Assert.Equal("default-val", _service.GetValue("Test.Key", "fallback"));
        _repoMock.Verify(r => r.CreateAuditAsync(It.Is<SystemConfigAudit>(a =>
            a.NewValue == "default-val" && a.ChangeReason == "Reset to default")), Times.Once);
    }

    [Fact]
    public async Task GetAllConfigsAsync_ReturnsMappedDtos()
    {
        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync(
        [
            new SystemConfig { Id = 1, Key = "A.Key", Value = "1", Category = "A", DataType = "Int", Description = "Desc" },
            new SystemConfig { Id = 2, Key = "B.Key", Value = "true", Category = "B", DataType = "Bool", Description = "Desc2" }
        ]);

        var result = (await _service.GetAllConfigsAsync()).ToList();

        Assert.Equal(2, result.Count);
        Assert.Equal("A.Key", result[0].Key);
        Assert.Equal("B.Key", result[1].Key);
    }

    [Fact]
    public async Task SetValue_RejectsInvalidValue()
    {
        var config = new SystemConfig
        {
            Key = "Test.Int",
            Value = "50",
            DataType = "Int",
            ValidationRule = """{"min":1,"max":100}""",
            Category = "Test",
            Description = "Test"
        };

        _repoMock.Setup(r => r.GetAllAsync()).ReturnsAsync([config]);
        _repoMock.Setup(r => r.GetByKeyAsync("Test.Int")).ReturnsAsync(config);
        await _service.RefreshCacheAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.SetValueAsync("Test.Int", "999", "admin"));
    }
}

/// <summary>
/// Integration tests that verify SystemConfigService works correctly against a real PostgreSQL database.
/// Tests the actual startup scenarios: no table (before migrations), after migrations, seeding real data.
/// Uses shared Testcontainers PostgreSQL via the collection fixture.
/// </summary>
[Trait("Category", "Integration")]
[Collection("PostgreSqlContainer")]
public class SystemConfigServiceIntegrationTests : IAsyncLifetime
{
    private readonly PostgreSqlContainerFixture _fixture;
    private AppDbContext _dbContext = null!;
    private ServiceProvider _serviceProvider = null!;

    public SystemConfigServiceIntegrationTests(PostgreSqlContainerFixture fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        // Use a separate database per test class to avoid interfering with other integration tests
        var connStr = _fixture.PostgreSqlContainer.GetConnectionString();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connStr)
            .Options;

        _dbContext = new AppDbContext(options);

        // Drop and recreate the SystemConfigs/SystemConfigAudits tables to get a clean slate
        await _dbContext.Database.ExecuteSqlRawAsync(
            "DROP TABLE IF EXISTS \"SystemConfigAudits\"; DROP TABLE IF EXISTS \"SystemConfigs\";");
    }

    public async Task DisposeAsync()
    {
        if (_serviceProvider is IAsyncDisposable asyncDisposable)
            await asyncDisposable.DisposeAsync();
        else
            _serviceProvider?.Dispose();

        await _dbContext.DisposeAsync();
    }

    private (SystemConfigService Service, IServiceProvider Provider) BuildRealServices()
    {
        var connStr = _fixture.PostgreSqlContainer.GetConnectionString();

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(opt => opt.UseNpgsql(connStr));
        services.AddScoped<ISystemConfigRepository, SystemConfigRepository>();
        services.AddSingleton<ISystemConfigService>(sp => new SystemConfigService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Mock.Of<ILogger<SystemConfigService>>()));
        services.AddSingleton(sp => new SystemConfigSeederService(
            sp.GetRequiredService<IServiceScopeFactory>(),
            Mock.Of<ILogger<SystemConfigSeederService>>()));

        _serviceProvider = services.BuildServiceProvider();
        var service = (SystemConfigService)_serviceProvider.GetRequiredService<ISystemConfigService>();
        return (service, _serviceProvider);
    }

    [Fact]
    public void GetValue_ReturnsDefault_WhenTableDoesNotExist()
    {
        // Table doesn't exist (no migrations yet) — this is the exact scenario that caused the startup hang
        var (service, _) = BuildRealServices();

        // Must return the default without hanging or throwing
        var task = Task.Run(() => service.GetValue("Cache.DefaultTTLMinutes", 5));
        var completed = task.Wait(TimeSpan.FromSeconds(10));

        Assert.True(completed, "GetValue must not hang when SystemConfigs table doesn't exist");
        Assert.Equal(5, task.Result);
    }

    [Fact]
    public void GetValue_MultipleCallsReturnDefaults_WhenTableDoesNotExist()
    {
        var (service, _) = BuildRealServices();

        // Multiple GetValue calls should all return defaults, not hang on second call due to semaphore issues
        var task = Task.Run(() =>
        {
            var a = service.GetValue("Cache.DefaultTTLMinutes", 5);
            var b = service.GetValue("Cache.LongTTLMinutes", 60);
            var c = service.GetValue("Cache.SlidingExpirationMinutes", 30);
            return (a, b, c);
        });
        var completed = task.Wait(TimeSpan.FromSeconds(10));

        Assert.True(completed, "Multiple GetValue calls must not deadlock");
        Assert.Equal(5, task.Result.a);
        Assert.Equal(60, task.Result.b);
        Assert.Equal(30, task.Result.c);
    }

    [Fact]
    public async Task Seeder_InsertsRealConfigsIntoDatabase()
    {
        // Create the table first (simulate migrations have run)
        await _dbContext.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""SystemConfigs"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL UNIQUE,
                ""Category"" VARCHAR(100) NOT NULL,
                ""Value"" TEXT NOT NULL,
                ""DataType"" VARCHAR(50) NOT NULL,
                ""DefaultValue"" TEXT,
                ""Description"" TEXT NOT NULL,
                ""RequiresRestart"" BOOLEAN NOT NULL DEFAULT false,
                ""ValidationRule"" TEXT,
                ""CreatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedBy"" TEXT
            );
            CREATE TABLE IF NOT EXISTS ""SystemConfigAudits"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL,
                ""OldValue"" TEXT,
                ""NewValue"" TEXT,
                ""ChangedBy"" TEXT NOT NULL,
                ""ChangedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""ChangeReason"" TEXT
            );");

        var (service, provider) = BuildRealServices();

        // Run the seeder against real Postgres
        var seeder = provider.GetRequiredService<SystemConfigSeederService>();
        await seeder.StartAsync(CancellationToken.None);

        // Verify data is actually in the database
        var configs = await _dbContext.SystemConfigs.ToListAsync();
        Assert.True(configs.Count > 0, "Seeder should have inserted rows into real database");

        // Verify specific values
        var cacheTtl = configs.FirstOrDefault(c => c.Key == "Cache.DefaultTTLMinutes");
        Assert.NotNull(cacheTtl);
        Assert.Equal("5", cacheTtl.Value);
        Assert.Equal("Int", cacheTtl.DataType);
        Assert.Equal("Cache", cacheTtl.Category);

    }

    [Fact]
    public async Task GetValue_ReturnsRealDatabaseValues_AfterSeeding()
    {
        // Create tables and seed
        await _dbContext.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""SystemConfigs"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL UNIQUE,
                ""Category"" VARCHAR(100) NOT NULL,
                ""Value"" TEXT NOT NULL,
                ""DataType"" VARCHAR(50) NOT NULL,
                ""DefaultValue"" TEXT,
                ""Description"" TEXT NOT NULL,
                ""RequiresRestart"" BOOLEAN NOT NULL DEFAULT false,
                ""ValidationRule"" TEXT,
                ""CreatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedBy"" TEXT
            );
            CREATE TABLE IF NOT EXISTS ""SystemConfigAudits"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL,
                ""OldValue"" TEXT,
                ""NewValue"" TEXT,
                ""ChangedBy"" TEXT NOT NULL,
                ""ChangedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""ChangeReason"" TEXT
            );");

        var (service, provider) = BuildRealServices();

        // Seed real data
        var seeder = provider.GetRequiredService<SystemConfigSeederService>();
        await seeder.StartAsync(CancellationToken.None);

        // Refresh cache from real DB
        await service.RefreshCacheAsync();

        // These are real values from the database, not mocked defaults
        Assert.Equal(5, service.GetValue("Cache.DefaultTTLMinutes", 999));
        Assert.Equal(60, service.GetValue("Cache.LongTTLMinutes", 999));
        Assert.Equal(600, service.GetValue("FileProcessing.ThumbnailMaxDimension", 999));

        // Defaults should NOT be returned (999) since we have real data
        Assert.NotEqual(999, service.GetValue("Cache.DefaultTTLMinutes", 999));
    }

    [Fact]
    public async Task SetValue_PersistsToRealDatabase()
    {
        // Create tables and seed
        await _dbContext.Database.ExecuteSqlRawAsync(@"
            CREATE TABLE IF NOT EXISTS ""SystemConfigs"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL UNIQUE,
                ""Category"" VARCHAR(100) NOT NULL,
                ""Value"" TEXT NOT NULL,
                ""DataType"" VARCHAR(50) NOT NULL,
                ""DefaultValue"" TEXT,
                ""Description"" TEXT NOT NULL,
                ""RequiresRestart"" BOOLEAN NOT NULL DEFAULT false,
                ""ValidationRule"" TEXT,
                ""CreatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""UpdatedBy"" TEXT
            );
            CREATE TABLE IF NOT EXISTS ""SystemConfigAudits"" (
                ""Id"" SERIAL PRIMARY KEY,
                ""Key"" VARCHAR(256) NOT NULL,
                ""OldValue"" TEXT,
                ""NewValue"" TEXT,
                ""ChangedBy"" TEXT NOT NULL,
                ""ChangedAt"" TIMESTAMP WITH TIME ZONE NOT NULL DEFAULT CURRENT_TIMESTAMP,
                ""ChangeReason"" TEXT
            );");

        var (service, provider) = BuildRealServices();

        var seeder = provider.GetRequiredService<SystemConfigSeederService>();
        await seeder.StartAsync(CancellationToken.None);
        await service.RefreshCacheAsync();

        // Update a value
        await service.SetValueAsync("Cache.DefaultTTLMinutes", "15", "test-admin", "Integration test");

        // Verify in-memory cache updated
        Assert.Equal(15, service.GetValue("Cache.DefaultTTLMinutes", 999));

        // Verify it's actually persisted in the database
        var dbValue = await _dbContext.SystemConfigs.FirstAsync(c => c.Key == "Cache.DefaultTTLMinutes");
        Assert.Equal("15", dbValue.Value);

        // Verify audit trail was created in the database
        var audit = await _dbContext.SystemConfigAudits
            .FirstOrDefaultAsync(a => a.Key == "Cache.DefaultTTLMinutes");
        Assert.NotNull(audit);
        Assert.Equal("5", audit.OldValue);
        Assert.Equal("15", audit.NewValue);
        Assert.Equal("test-admin", audit.ChangedBy);
        Assert.Equal("Integration test", audit.ChangeReason);
    }
}
