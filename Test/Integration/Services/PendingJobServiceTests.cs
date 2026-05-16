using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Integration.Services;

public class PendingJobServiceTests : IntegrationTestBase
{
    private readonly IPendingJobService _pendingJobService;
    private readonly IServiceScope _scope;

    public PendingJobServiceTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
        : base(output, containerFixture)
    {
        // Must wait for factory to be initialized
        InitializeAsync().GetAwaiter().GetResult();

        _scope = Factory!.Services.CreateScope();
        _pendingJobService = _scope.ServiceProvider.GetRequiredService<IPendingJobService>();
    }

    // Override DisposeAsync to dispose scope
    public override async Task DisposeAsync()
    {
        _scope.Dispose();
        await base.DisposeAsync();
    }

    [Fact]
    public async Task TryAddPendingJobAsync_ShouldAddJob_WhenJobDoesNotExist()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId1";

        // Act
        var result = await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Assert
        Assert.True(result);
        var job = await DbContext!.PendingJobs.FirstOrDefaultAsync(j => j.JobType == type && j.ReferenceId == id);
        Assert.NotNull(job);
        Assert.Equal("Queued", job.Status);
    }

    [Fact]
    public async Task TryAddPendingJobAsync_ShouldReturnFalse_WhenJobAlreadyExists()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId2";
        await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Act
        var result = await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Assert
        Assert.False(result);
        var count = await DbContext!.PendingJobs.CountAsync(j => j.JobType == type && j.ReferenceId == id);
        Assert.Equal(1, count);
    }

    [Fact]
    public async Task IsJobPendingAsync_ShouldReturnTrue_WhenJobExists()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId3";
        await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Act
        var result = await _pendingJobService.IsJobPendingAsync(type, id);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task StartJobAsync_ShouldUpdateStatusToRunning_WhenJobExists()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId4";
        await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Act
        var result = await _pendingJobService.StartJobAsync(type, id);

        // Assert
        Assert.True(result);

        // Reload from distinct DB context to ensure persistence
        using var checkScope = Factory!.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var job = await checkDb.PendingJobs.FirstOrDefaultAsync(j => j.JobType == type && j.ReferenceId == id);
        Assert.NotNull(job);
        Assert.Equal("Running", job.Status);
    }

    [Fact]
    public async Task StartJobAsync_ShouldReturnFalse_WhenJobDoesNotExist()
    {
        // Act
        var result = await _pendingJobService.StartJobAsync("NonExistent", "Nope");

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task FailJobAsync_ShouldUpdateStatusToStale()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId5";
        await _pendingJobService.TryAddPendingJobAsync(type, id);
        await _pendingJobService.StartJobAsync(type, id);

        // Act
        await _pendingJobService.FailJobAsync(type, id, "Test failure");

        // Assert
        using var checkScope = Factory!.Services.CreateScope();
        var checkDb = checkScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var job = await checkDb.PendingJobs.FirstOrDefaultAsync(j => j.JobType == type && j.ReferenceId == id);
        Assert.NotNull(job);
        Assert.Equal("Stale", job.Status);
    }

    [Fact]
    public async Task RemovePendingJobAsync_ShouldRemoveJob()
    {
        // Arrange
        var type = "TestType";
        var id = "TestId6";
        await _pendingJobService.TryAddPendingJobAsync(type, id);

        // Act
        await _pendingJobService.RemovePendingJobAsync(type, id);

        // Assert
        var pending = await _pendingJobService.IsJobPendingAsync(type, id);
        Assert.False(pending);
    }
}
