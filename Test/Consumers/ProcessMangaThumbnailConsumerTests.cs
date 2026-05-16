using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Messaging.Consumers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Services.Interfaces;
using MassTransit;
using MassTransit.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace Test.Consumers;

public class ProcessMangaThumbnailConsumerTests
{
    [Fact]
    public async Task Consume_WhenSuccessful_ShouldUpdateThumbnailAndRemovePendingJob()
    {
        var repositoryMock = new Mock<IMangaRepository>();
        var fileProcessingMock = new Mock<IFileProcessingService>();
        var pendingJobMock = new Mock<IPendingJobService>();
        var mangaPageServiceMock = new Mock<IMangaPageService>();

        repositoryMock.Setup(x => x.GetByIdAsync(1, false)).ReturnsAsync(new MangaDTO
        {
            MangaId = 1,
            Title = "Manga",
            FilePath = @"C:\manga\a.cbz",
            FileHash = "abc123"
        });

        fileProcessingMock
            .Setup(x => x.CreateMangaThumbnailAsync(It.IsAny<Manga>()))
            .ReturnsAsync(new MangaPage { ThumbnailImagePath = @"C:\thumbs\a.jpg" });

        repositoryMock
            .Setup(x => x.UpdateThumbnailAsync(1, @"C:\thumbs\a.jpg", It.IsAny<DateTimeOffset?>()))
            .ReturnsAsync(true);

        await using var provider = BuildProvider(repositoryMock, fileProcessingMock, pendingJobMock, mangaPageServiceMock, 3);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaThumbnailJob>(new
            {
                MangaId = 1,
                FilePath = @"C:\manga\a.cbz",
                ForceUpdate = true
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaThumbnailJob>());

            pendingJobMock.Verify(x => x.StartJobAsync(JobTypes.ProcessMangaThumbnail, "1"), Times.Once);
            pendingJobMock.Verify(x => x.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, "1"), Times.Once);
            pendingJobMock.Verify(x => x.FailJobAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);

            mangaPageServiceMock.Verify(x => x.PreGeneratePageThumbnailsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    [Fact]
    public async Task Consume_WhenMangaNotFound_ShouldRemovePendingAndExit()
    {
        var repositoryMock = new Mock<IMangaRepository>();
        var fileProcessingMock = new Mock<IFileProcessingService>();
        var pendingJobMock = new Mock<IPendingJobService>();
        var mangaPageServiceMock = new Mock<IMangaPageService>();

        repositoryMock.Setup(x => x.GetByIdAsync(42, false)).ReturnsAsync((MangaDTO?)null);

        await using var provider = BuildProvider(repositoryMock, fileProcessingMock, pendingJobMock, mangaPageServiceMock, 10);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaThumbnailJob>(new
            {
                MangaId = 42,
                FilePath = @"C:\manga\missing.cbz",
                ForceUpdate = false
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaThumbnailJob>());

            pendingJobMock.Verify(x => x.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, "42"), Times.Once);
            fileProcessingMock.Verify(x => x.CreateMangaThumbnailAsync(It.IsAny<Manga>()), Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    [Fact]
    public async Task Consume_WhenThumbnailGenerationFails_ShouldFailPendingJob()
    {
        var repositoryMock = new Mock<IMangaRepository>();
        var fileProcessingMock = new Mock<IFileProcessingService>();
        var pendingJobMock = new Mock<IPendingJobService>();
        var mangaPageServiceMock = new Mock<IMangaPageService>();

        repositoryMock.Setup(x => x.GetByIdAsync(7, false)).ReturnsAsync(new MangaDTO
        {
            MangaId = 7,
            Title = "Broken",
            FilePath = @"C:\manga\broken.cbz",
            FileHash = "hash"
        });

        fileProcessingMock
            .Setup(x => x.CreateMangaThumbnailAsync(It.IsAny<Manga>()))
            .ReturnsAsync((MangaPage?)null);

        await using var provider = BuildProvider(repositoryMock, fileProcessingMock, pendingJobMock, mangaPageServiceMock, 10);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaThumbnailJob>(new
            {
                MangaId = 7,
                FilePath = @"C:\manga\broken.cbz",
                ForceUpdate = true
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaThumbnailJob>());

            pendingJobMock.Verify(
                x => x.FailJobAsync(
                    JobTypes.ProcessMangaThumbnail,
                    "7",
                    "No decodable image found in archive"),
                Times.Once);
        }
        finally
        {
            await harness.Stop();
        }
    }

    [Fact]
    public async Task Consume_WhenRecentThumbnailExistsAndNotForced_ShouldSkipGeneration()
    {
        var tempThumbPath = Path.GetTempFileName();
        try
        {
            var repositoryMock = new Mock<IMangaRepository>();
            var fileProcessingMock = new Mock<IFileProcessingService>();
            var pendingJobMock = new Mock<IPendingJobService>();
            var mangaPageServiceMock = new Mock<IMangaPageService>();

            repositoryMock.Setup(x => x.GetByIdAsync(5, false)).ReturnsAsync(new MangaDTO
            {
                MangaId = 5,
                Title = "Fresh",
                FilePath = @"C:\manga\fresh.cbz",
                FileHash = "hash",
                ThumbnailPath = tempThumbPath,
                ThumbnailLastModified = DateTimeOffset.UtcNow.AddDays(-1)
            });

            await using var provider = BuildProvider(repositoryMock, fileProcessingMock, pendingJobMock, mangaPageServiceMock, 10);
            var harness = provider.GetRequiredService<ITestHarness>();

            await harness.Start();
            try
            {
                await harness.Bus.Publish<IProcessMangaThumbnailJob>(new
                {
                    MangaId = 5,
                    FilePath = @"C:\manga\fresh.cbz",
                    ForceUpdate = false
                });

                Assert.True(await harness.Consumed.Any<IProcessMangaThumbnailJob>());

                pendingJobMock.Verify(x => x.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, "5"), Times.Once);
                fileProcessingMock.Verify(x => x.CreateMangaThumbnailAsync(It.IsAny<Manga>()), Times.Never);
            }
            finally
            {
                await harness.Stop();
            }
        }
        finally
        {
            if (File.Exists(tempThumbPath))
            {
                File.Delete(tempThumbPath);
            }
        }
    }

    [Fact]
    public async Task Consume_ShouldNotTriggerPageThumbnailPreGeneration()
    {
        var repositoryMock = new Mock<IMangaRepository>();
        var fileProcessingMock = new Mock<IFileProcessingService>();
        var pendingJobMock = new Mock<IPendingJobService>();
        var mangaPageServiceMock = new Mock<IMangaPageService>();

        repositoryMock.Setup(x => x.GetByIdAsync(9, false)).ReturnsAsync(new MangaDTO
        {
            MangaId = 9,
            Title = "Manga",
            FilePath = @"C:\manga\nine.cbz",
            FileHash = "abc"
        });

        fileProcessingMock
            .Setup(x => x.CreateMangaThumbnailAsync(It.IsAny<Manga>()))
            .ReturnsAsync(new MangaPage { ThumbnailImagePath = @"C:\thumbs\nine.jpg" });

        repositoryMock
            .Setup(x => x.UpdateThumbnailAsync(9, @"C:\thumbs\nine.jpg", It.IsAny<DateTimeOffset?>()))
            .ReturnsAsync(true);

        await using var provider = BuildProvider(repositoryMock, fileProcessingMock, pendingJobMock, mangaPageServiceMock, 2);
        var harness = provider.GetRequiredService<ITestHarness>();

        await harness.Start();
        try
        {
            await harness.Bus.Publish<IProcessMangaThumbnailJob>(new
            {
                MangaId = 9,
                FilePath = @"C:\manga\nine.cbz",
                ForceUpdate = true
            });

            Assert.True(await harness.Consumed.Any<IProcessMangaThumbnailJob>());

            pendingJobMock.Verify(x => x.RemovePendingJobAsync(JobTypes.ProcessMangaThumbnail, "9"), Times.Once);
            pendingJobMock.Verify(x => x.FailJobAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            mangaPageServiceMock.Verify(x => x.PreGeneratePageThumbnailsAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }
        finally
        {
            await harness.Stop();
        }
    }

    private static ServiceProvider BuildProvider(
        Mock<IMangaRepository> repositoryMock,
        Mock<IFileProcessingService> fileProcessingMock,
        Mock<IPendingJobService> pendingJobMock,
        Mock<IMangaPageService> mangaPageServiceMock,
        int preGenerateCount)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MangaPageService:PreGeneratePageThumbnailCount"] = preGenerateCount.ToString()
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging(x => x.SetMinimumLevel(LogLevel.Warning));

        services.AddSingleton(repositoryMock.Object);
        services.AddSingleton(fileProcessingMock.Object);
        services.AddSingleton(pendingJobMock.Object);
        services.AddSingleton(mangaPageServiceMock.Object);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(Mock.Of<ILogger<ProcessMangaThumbnailConsumer>>());

        services.AddMassTransitTestHarness(x =>
        {
            x.AddConsumer<ProcessMangaThumbnailConsumer>();
            x.UsingInMemory((context, cfg) =>
            {
                cfg.ConfigureEndpoints(context);
            });
        });

        return services.BuildServiceProvider(true);
    }
}
