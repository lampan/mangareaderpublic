using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Models;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class ThumbnailGenerationJobTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ProcessMangaFileAsync_ShouldRegisterThumbnailAndMetadataJobsAsync()
        {
            // Arrange
            var testFilePath = CreateTestFile("test.cbz");
            var expectedHash = "testhash";

            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync(It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync((MangaExistenceInfo?)null);

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync(expectedHash);

            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 123; return m; });

            // Mock metadata reader to return something so hasMetadata is true
            MangaMetadataReaderMock.Setup(m => m.ExtractMetadataAsync(testFilePath))
                .ReturnsAsync(new Dictionary<string, object> { { "title", "Test Manga" } });

            // Setup archive analysis to return metadata path so HasMetadata is true
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "info.json"));

            // Act
            await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            // Verify that TryAddPendingJobAsync was called for both jobs
            PendingJobServiceMock.Verify(s => s.TryAddPendingJobAsync(JobTypes.ProcessMangaThumbnail, "123", It.IsAny<TimeSpan?>()), Times.Once);
            PendingJobServiceMock.Verify(s => s.TryAddPendingJobAsync(JobTypes.ProcessMangaMetadata, "123", It.IsAny<TimeSpan?>()), Times.Once);

            // Verify they were published
            VerifyThumbnailJobPublishedForManga(123);
        }
    }
}
