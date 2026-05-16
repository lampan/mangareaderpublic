using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Test.Helpers;
using Xunit.Abstractions;

namespace Test.Integration.Consumers;

[Trait("Category", "Integration")]
[Collection("PostgreSqlContainer")]
public class PruneOrphanThumbnailsConsumerIntegrationTests : IntegrationTestBase
{
    private string _thumbnailRoot = string.Empty;

    public PruneOrphanThumbnailsConsumerIntegrationTests(
        ITestOutputHelper output,
        PostgreSqlContainerFixture containerFixture)
        : base(output, containerFixture)
    {
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);

        _thumbnailRoot = Path.Combine(Path.GetTempPath(), $"prune_thumbs_{Guid.NewGuid():N}");

        services.PostConfigure<MangaReaderV3API.Data.Repositories.FileProcessingOptions>(options =>
        {
            options.ThumbnailDirectory = _thumbnailRoot;
        });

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

        services.AddMassTransitTestHarness(x =>
        {
            x.AddConsumer<PruneOrphanThumbnailsConsumer>();

            x.UsingInMemory((context, cfg) =>
            {
                cfg.ConfigureEndpoints(context);
            });
        });
    }

    protected override Task SeedDatabase(AppDbContext dbContext)
    {
        return Task.CompletedTask;
    }

    [Fact]
    public async Task PruneOrphanThumbnailsConsumer_ShouldDeleteOrphans_AndTrackPendingAndHistory()
    {
        Directory.CreateDirectory(_thumbnailRoot);

        var referencedRelative = Path.Combine("aa", "bb", "keep.webp").Replace('\\', '/');
        var orphanRelative = Path.Combine("aa", "bb", "orphan.webp").Replace('\\', '/');
        var referencedFull = Path.Combine(_thumbnailRoot, referencedRelative.Replace('/', Path.DirectorySeparatorChar));
        var orphanFull = Path.Combine(_thumbnailRoot, orphanRelative.Replace('/', Path.DirectorySeparatorChar));

        Directory.CreateDirectory(Path.GetDirectoryName(referencedFull)!);
        await File.WriteAllBytesAsync(referencedFull, [1, 2, 3]);
        await File.WriteAllBytesAsync(orphanFull, [4, 5, 6]);

        using (var seedScope = Factory!.Services.CreateScope())
        {
            var db = seedScope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Mangas.Add(new Manga
            {
                Title = "Prune Consumer Test Manga",
                FilePath = "/integration/prune.zip",
                FileHash = "prune_consumer_hash",
                ThumbnailPath = referencedRelative,
                DateAdded = DateTimeOffset.UtcNow,
                LastModified = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var harness = Factory!.Services.GetRequiredService<ITestHarness>();
        await harness.Start();
        try
        {
            await harness.Bus.Publish<IPruneOrphanThumbnailsJob>(new { });
            Assert.True(await harness.Consumed.Any<IPruneOrphanThumbnailsJob>());

            var pendingRemoved = false;
            JobHistory? historyEntry = null;

            for (var i = 0; i < 40; i++)
            {
                await Task.Delay(100);
                using var verifyScope = Factory.Services.CreateScope();
                var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

                pendingRemoved = !await db.PendingJobs.AnyAsync(x =>
                    x.JobType == JobTypes.PruneOrphanThumbnails &&
                    x.ReferenceId == "orphan-thumbnail-prune");

                historyEntry = await db.JobHistory
                    .OrderByDescending(x => x.StartedAt)
                    .FirstOrDefaultAsync(x => x.JobType == JobTypes.PruneOrphanThumbnails);

                if (pendingRemoved && historyEntry?.Status == "Completed")
                {
                    break;
                }
            }

            Assert.True(pendingRemoved, "PendingJobs entry was not removed by consumer completion.");
            Assert.NotNull(historyEntry);
            Assert.Equal("Completed", historyEntry!.Status);
            Assert.True(File.Exists(referencedFull), "Referenced thumbnail should remain.");
            Assert.False(File.Exists(orphanFull), "Orphan thumbnail should be deleted.");
        }
        finally
        {
            await harness.Stop();
            try
            {
                if (Directory.Exists(_thumbnailRoot))
                {
                    Directory.Delete(_thumbnailRoot, true);
                }
            }
            catch
            {
                // Best-effort cleanup only.
            }
        }
    }
}
