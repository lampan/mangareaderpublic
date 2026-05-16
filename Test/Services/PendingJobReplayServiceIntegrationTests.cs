using FluentAssertions;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Test.Helpers;

namespace Test.Services;

[Collection("PostgreSqlContainer")]
public class PendingJobReplayServiceIntegrationTests(PostgreSqlContainerFixture fixture) : IAsyncLifetime
{
    private readonly PostgreSqlContainerFixture _fixture = fixture;
    private ServiceProvider? _provider;
    private ITestHarness? _harness;

    public async Task InitializeAsync()
    {
        _provider = BuildProvider(_fixture.PostgreSqlContainer.GetConnectionString());
        _harness = _provider.GetRequiredService<ITestHarness>();
        await _harness.Start();

        using var scope = _provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await _fixture.CleanDatabaseAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (_harness != null)
        {
            await _harness.Stop();
        }

        if (_provider != null)
        {
            await _provider.DisposeAsync();
        }
    }

    [Fact]
    public async Task Replay_ShouldPublishQueuedProcessMangaFileJob()
    {
        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.PendingJobs.Add(new PendingJob
            {
                JobType = JobTypes.ProcessMangaFile,
                ReferenceId = "/library/A.cbz",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-20),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-20)
            });
            await db.SaveChangesAsync();
        }

        var replay = CreateReplayService(_provider!);
        await replay.RunReplayAsync();

        (await _harness!.Published.Any<IProcessMangaFileJob>()).Should().BeTrue();
        var published = _harness.Published.Select<IProcessMangaFileJob>()
            .Select(x => x.Context.Message)
            .ToList();
        published.Should().ContainSingle(x => x.FilePath == "/library/A.cbz");
    }

    [Fact]
    public async Task Replay_ShouldRemoveAlreadyCompletedAndMarkInvalidAsStale()
    {
        long completedPendingId;
        long invalidThumbnailPendingId;

        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var validManga = new Manga
            {
                MangaId = 1001,
                Title = "Replay Test",
                FilePath = "/library/replay-test.cbz"
            };
            db.Mangas.Add(validManga);

            var completedPending = new PendingJob
            {
                JobType = JobTypes.ProcessMangaFile,
                ReferenceId = "/library/already-completed.cbz",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-30),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-30)
            };
            db.PendingJobs.Add(completedPending);

            db.JobHistory.Add(new JobHistory
            {
                JobName = nameof(IProcessMangaFileJob),
                JobType = JobTypes.ProcessMangaFile,
                ReferenceId = "/library/already-completed.cbz",
                Status = "Completed",
                StartedAt = DateTime.UtcNow.AddMinutes(-5),
                CompletedAt = DateTime.UtcNow.AddMinutes(-4)
            });

            var invalidThumbnailPending = new PendingJob
            {
                JobType = JobTypes.ProcessMangaThumbnail,
                ReferenceId = "999999",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-30),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-30)
            };
            db.PendingJobs.Add(invalidThumbnailPending);

            var validThumbnailPending = new PendingJob
            {
                JobType = JobTypes.ProcessMangaThumbnail,
                ReferenceId = "1001",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-30),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-30)
            };
            db.PendingJobs.Add(validThumbnailPending);

            await db.SaveChangesAsync();
            completedPendingId = completedPending.Id;
            invalidThumbnailPendingId = invalidThumbnailPending.Id;
        }

        var replay = CreateReplayService(_provider!);
        await replay.RunReplayAsync();

        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var completedPendingExists = await db.PendingJobs.AnyAsync(j => j.Id == completedPendingId);
            completedPendingExists.Should().BeFalse();

            var invalidPending = await db.PendingJobs.SingleAsync(j => j.Id == invalidThumbnailPendingId);
            invalidPending.Status.Should().Be("Stale");
        }

        (await _harness!.Published.Any<IProcessMangaThumbnailJob>()).Should().BeTrue();
        var publishedThumbnailJobs = _harness.Published.Select<IProcessMangaThumbnailJob>()
            .Select(x => x.Context.Message)
            .ToList();
        publishedThumbnailJobs.Should().ContainSingle(x => x.MangaId == 1001 && x.FilePath == "/library/replay-test.cbz");
    }

    [Fact]
    public async Task Replay_ShouldPublishQueuedProcessMangaMetadataJob_WhenMangaExists()
    {
        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Mangas.Add(new Manga
            {
                MangaId = 2001,
                Title = "Metadata Replay",
                FilePath = "/library/metadata-replay.cbz"
            });

            db.PendingJobs.Add(new PendingJob
            {
                JobType = JobTypes.ProcessMangaMetadata,
                ReferenceId = "2001",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-15),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-15)
            });

            await db.SaveChangesAsync();
        }

        var replay = CreateReplayService(_provider!);
        await replay.RunReplayAsync();

        (await _harness!.Published.Any<IProcessMangaMetadataJob>()).Should().BeTrue();
        var published = _harness.Published.Select<IProcessMangaMetadataJob>()
            .Select(x => x.Context.Message)
            .ToList();
        published.Should().ContainSingle(x => x.MangaId == 2001 && x.FilePath == "/library/metadata-replay.cbz");
    }

    [Fact]
    public async Task Replay_ShouldSkipFreshQueuedJobs_WhenMinQueuedAgeNotMet()
    {
        long pendingId;
        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = new PendingJob
            {
                JobType = JobTypes.ProcessMangaFile,
                ReferenceId = "/library/fresh.cbz",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow,
                LastUpdated = DateTimeOffset.UtcNow
            };
            db.PendingJobs.Add(pending);
            await db.SaveChangesAsync();
            pendingId = pending.Id;
        }

        var replay = CreateReplayService(_provider!, new Dictionary<string, string?>
        {
            ["PendingReplay:MinQueuedAgeSeconds"] = "3600"
        });
        await replay.RunReplayAsync();

        (await _harness!.Published.Any<IProcessMangaFileJob>()).Should().BeFalse();
        using var verifyScope = _provider!.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pendingRow = await verifyDb.PendingJobs.SingleAsync(j => j.Id == pendingId);
        pendingRow.Status.Should().Be("Queued");
    }

    [Fact]
    public async Task Replay_ShouldDoNothing_WhenDisabled()
    {
        long pendingId;
        using (var scope = _provider!.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var pending = new PendingJob
            {
                JobType = JobTypes.ProcessMangaFile,
                ReferenceId = "/library/disabled.cbz",
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow.AddMinutes(-10),
                LastUpdated = DateTimeOffset.UtcNow.AddMinutes(-10)
            };
            db.PendingJobs.Add(pending);
            await db.SaveChangesAsync();
            pendingId = pending.Id;
        }

        var replay = CreateReplayService(_provider!, new Dictionary<string, string?>
        {
            ["PendingReplay:Enabled"] = "false"
        });
        await replay.RunReplayAsync();

        (await _harness!.Published.Any<IProcessMangaFileJob>()).Should().BeFalse();
        using var verifyScope = _provider!.CreateScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pendingRow = await verifyDb.PendingJobs.SingleAsync(j => j.Id == pendingId);
        pendingRow.Status.Should().Be("Queued");
    }

    private static IConfiguration BuildReplayConfiguration(IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["PendingReplay:Enabled"] = "true",
            ["PendingReplay:StartupDelaySeconds"] = "0",
            ["PendingReplay:BatchSize"] = "500",
            ["PendingReplay:MinQueuedAgeSeconds"] = "0",
            ["PendingReplay:CompletedLookbackHours"] = "24"
        };

        if (overrides != null)
        {
            foreach (var pair in overrides)
            {
                values[pair.Key] = pair.Value;
            }
        }

        return new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
    }

    private TestablePendingJobReplayService CreateReplayService(
        IServiceProvider provider,
        IReadOnlyDictionary<string, string?>? configOverrides = null)
    {
        var scopeFactory = provider.GetRequiredService<IServiceScopeFactory>();
        var bus = provider.GetRequiredService<IBus>();
        var configuration = BuildReplayConfiguration(configOverrides);
        var logger = provider.GetRequiredService<ILogger<PendingJobReplayService>>();
        return new TestablePendingJobReplayService(scopeFactory, bus, configuration, logger);
    }

    private static ServiceProvider BuildProvider(string connectionString)
    {
        var config = BuildReplayConfiguration();

        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(config);
        services.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Warning));
        services.AddDbContext<AppDbContext>(opts => opts.UseNpgsql(connectionString));
        services.AddMassTransitTestHarness(x =>
        {
            x.UsingInMemory((context, cfg) =>
            {
                cfg.ConfigureEndpoints(context);
            });
        });

        return services.BuildServiceProvider(true);
    }

    private sealed class TestablePendingJobReplayService(
        IServiceScopeFactory scopeFactory,
        IBus bus,
        IConfiguration configuration,
        ILogger<PendingJobReplayService> logger)
        : PendingJobReplayService(scopeFactory, bus, configuration, logger)
    {
        public Task RunReplayAsync(CancellationToken cancellationToken = default) => ExecuteAsync(cancellationToken);
    }
}
