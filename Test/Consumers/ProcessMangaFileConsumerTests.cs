using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace Test.Consumers;

public class ProcessMangaFileConsumerTests
{
    [Fact]
    public async Task Consume_WhenProcessingSucceeds_ShouldPublishEventAndRemovePendingJob()
    {
        var scannerMock = new Mock<IMangaFileScanner>();
        var pendingJobMock = new Mock<IPendingJobService>();

        pendingJobMock
            .Setup(x => x.StartJobAsync("ProcessMangaFile", It.IsAny<string>()))
            .ReturnsAsync(true);

        scannerMock
            .Setup(x => x.ProcessMangaFileAsync(
                It.IsAny<string>(),
                It.IsAny<bool>(),
                false,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Manga
            {
                MangaId = 123,
                Title = "Test Manga",
                FilePath = @"C:\manga\test.cbz"
            });

        await using var provider = BuildProvider(scannerMock, pendingJobMock);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaFileJob>(new
            {
                FilePath = @"C:\manga\test.cbz",
                ForceUpdate = false,
                ScanRootPath = @"C:\manga"
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>());
            Assert.True(await harness.Published.Any<IMangaProcessedEvent>());

            pendingJobMock.Verify(
                x => x.RemovePendingJobAsync("ProcessMangaFile", @"C:\manga\test.cbz"),
                Times.Once);

            pendingJobMock.Verify(
                x => x.FailJobAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
                Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    [Fact]
    public async Task Consume_WhenStartJobReturnsFalse_ShouldSkipProcessing()
    {
        var scannerMock = new Mock<IMangaFileScanner>();
        var pendingJobMock = new Mock<IPendingJobService>();

        pendingJobMock
            .Setup(x => x.StartJobAsync("ProcessMangaFile", It.IsAny<string>()))
            .ReturnsAsync(false);

        await using var provider = BuildProvider(scannerMock, pendingJobMock);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaFileJob>(new
            {
                FilePath = @"C:\manga\skip.cbz",
                ForceUpdate = false,
                ScanRootPath = @"C:\manga"
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>());
            Assert.False(await harness.Published.Any<IMangaProcessedEvent>());

            scannerMock.Verify(
                x => x.ProcessMangaFileAsync(
                    It.IsAny<string>(),
                    It.IsAny<bool>(),
                    It.IsAny<bool>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()),
                Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    [Fact]
    public async Task Consume_WhenFileNotFound_ShouldFailPendingJob()
    {
        var scannerMock = new Mock<IMangaFileScanner>();
        var pendingJobMock = new Mock<IPendingJobService>();

        pendingJobMock
            .Setup(x => x.StartJobAsync("ProcessMangaFile", It.IsAny<string>()))
            .ReturnsAsync(true);

        scannerMock
            .Setup(x => x.ProcessMangaFileAsync(
                It.IsAny<string>(),
                It.IsAny<bool>(),
                false,
                It.IsAny<string?>(),
                It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FileNotFoundException("missing"));

        await using var provider = BuildProvider(scannerMock, pendingJobMock);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaFileJob>(new
            {
                FilePath = @"C:\manga\missing.cbz",
                ForceUpdate = false,
                ScanRootPath = @"C:\manga"
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaFileJob>());
            Assert.False(await harness.Published.Any<IMangaProcessedEvent>());

            pendingJobMock.Verify(
                x => x.FailJobAsync(
                    "ProcessMangaFile",
                    @"C:\manga\missing.cbz",
                    It.Is<string>(r => r.Contains("File not found", StringComparison.OrdinalIgnoreCase))),
                Times.Once);

            pendingJobMock.Verify(
                x => x.RemovePendingJobAsync("ProcessMangaFile", @"C:\manga\missing.cbz"),
                Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    private static ServiceProvider BuildProvider(
        Mock<IMangaFileScanner> scannerMock,
        Mock<IPendingJobService> pendingJobMock)
    {
        var services = new ServiceCollection();
        services.AddLogging(x => x.SetMinimumLevel(LogLevel.Warning));

        services.AddSingleton(scannerMock.Object);
        services.AddSingleton(pendingJobMock.Object);
        services.AddSingleton(Mock.Of<ILogger<ProcessMangaFileConsumer>>());

        services.AddMassTransitTestHarness(x =>
        {
            x.AddConsumer<ProcessMangaFileConsumer>();
            x.UsingInMemory((context, cfg) =>
            {
                cfg.ConfigureEndpoints(context);
            });
        });

        return services.BuildServiceProvider(true);
    }
}
