using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Monitoring;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using MassTransit.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using Test.Helpers;
using Xunit.Abstractions;

namespace Test.Integration.Consumers;

[Trait("Category", "Integration")]
[Collection("PostgreSqlContainer")]
public class ProcessMangaFileConsumerJobTrackingIntegrationTests : IntegrationTestBase
{
    private readonly Mock<IMangaFileScanner> _scannerMock = new();

    public ProcessMangaFileConsumerJobTrackingIntegrationTests(
        ITestOutputHelper output,
        PostgreSqlContainerFixture containerFixture)
        : base(output, containerFixture)
    {
    }

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);

        // Replace scanner with deterministic mock so the consumer path is stable in integration test.
        var scannerDescriptors = services.Where(d => d.ServiceType == typeof(IMangaFileScanner)).ToList();
        foreach (var descriptor in scannerDescriptors)
        {
            services.Remove(descriptor);
        }

        _scannerMock
            .Setup(x => x.ProcessMangaFileAsync(
                It.IsAny<string>(),
                It.IsAny<bool>(),
                false,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((string filePath, bool _, bool _, string? _, CancellationToken _) => new Manga
            {
                MangaId = 901,
                Title = "Queue Integration Manga",
                FilePath = filePath
            });

        services.AddSingleton(_scannerMock.Object);

        // Reconfigure MassTransit harness with explicit JobHistoryObserver so we assert DB-backed history flow.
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
            x.AddConsumer<ProcessMangaFileConsumer>();
            x.AddConsumeObserver<JobHistoryObserver>();

            x.UsingInMemory((context, cfg) =>
            {
                cfg.ConfigureEndpoints(context);
            });
        });
    }

    [Fact]
    public async Task ProcessMangaFileConsumer_ShouldUpdatePendingJobsAndJobHistory_EndToEnd()
    {
        var filePath = $@"C:\integration\queue-{Guid.NewGuid():N}.cbz";

        using (var arrangeScope = Factory!.Services.CreateScope())
        {
            var db = arrangeScope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.PendingJobs.Add(new PendingJob
            {
                JobType = "ProcessMangaFile",
                ReferenceId = filePath,
                Status = "Queued",
                CreatedAt = DateTimeOffset.UtcNow,
                LastUpdated = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var harness = Factory!.Services.GetRequiredService<ITestHarness>();
        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaFileJob>(new
            {
                FilePath = filePath,
                ForceUpdate = false,
                ScanRootPath = @"C:\integration"
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>());

            var pendingRemoved = false;
            JobHistory? historyEntry = null;

            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(100);
                using var verifyScope = Factory.Services.CreateScope();
                var db = verifyScope.ServiceProvider.GetRequiredService<AppDbContext>();

                pendingRemoved = !await db.PendingJobs
                    .AnyAsync(x => x.JobType == "ProcessMangaFile" && x.ReferenceId == filePath);

                historyEntry = await db.JobHistory
                    .OrderByDescending(x => x.StartedAt)
                    .FirstOrDefaultAsync(x =>
                        x.JobType == MangaReaderAPI.Data.JobTypes.ProcessMangaFile &&
                        x.ReferenceId == filePath);

                if (pendingRemoved && historyEntry?.Status == "Completed")
                {
                    break;
                }
            }

            Assert.True(pendingRemoved, "PendingJobs entry was not removed by consumer completion.");
            Assert.NotNull(historyEntry);
            Assert.Equal("Completed", historyEntry!.Status);
            Assert.Equal("Queue Integration Manga", historyEntry.ReferenceName);
            Assert.Contains("Processed", historyEntry.Details ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await harness.Stop();
        }
    }
}
