using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerFastScanTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ScanDirectoryAsync_WithUnchangedFiles_ShouldSkipThem()
        {
            // Arrange
            var file1 = CreateTestFile("manga1.cbz");
            var file2 = CreateTestFile("manga2.cbz");

            var file1Info = new FileInfo(file1);
            var file2Info = new FileInfo(file2);

            // Mock metadata map to simulate files already in DB with same size/time
            var metadataMap = new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>
            {
                { file1, (file1Info.Length, file1Info.LastWriteTimeUtc, "hash1", "thumb.jpg") },
                { file2, (file2Info.Length, file2Info.LastWriteTimeUtc, "hash2", "thumb.jpg") }
            };

            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(metadataMap);

            // Act
            var result = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert
            Assert.Equal(2, result.processed);
            // Verify that ProcessMangaFileAsync was NOT called for these files
            // (Because they were skipped by the heuristic)
            // Wait, I can't easily verify the internal call without more setup, 
            // but I can verify that the repository's BulkCreate was NOT called for them.

            // Actually, I can check the logs if I had a custom logger, but I'll trust the logic 
            // IF the tests pass and I add some verification on repository interactions.

            RepositoryMock.Verify(r => r.FindExistingMangaInfoAsync(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
            FileProcessingServiceMock.Verify(s => s.CalculateFileHashAsync(It.IsAny<string>()), Times.Never);
        }

        [Fact]
        public async Task ScanDirectoryAsync_WithChangedFiles_ShouldProcessThem()
        {
            // Arrange
            var file1 = CreateTestFile("manga1.cbz");
            var file1Info = new FileInfo(file1);

            // Mock metadata map with DIFFERENT size to trigger full scan
            var metadataMap = new Dictionary<string, (long Size, DateTimeOffset? LastModified, string Hash, string? ThumbnailPath)>
            {
                { file1, (file1Info.Length + 1, file1Info.LastWriteTimeUtc, "oldhash", "thumb.jpg") }
            };

            RepositoryMock.Setup(r => r.GetMangaMetadataMapAsync(It.IsAny<string>()))
                .ReturnsAsync(metadataMap);

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(file1))
                .ReturnsAsync("newhash");

            RepositoryMock.Setup(r => r.FindExistingMangaInfoAsync("newhash", file1))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = 1,
                    ExistingFilePath = file1,
                    ExistingFileHash = "newhash",
                    ExistingFileSize = file1Info.Length,
                    ExistingLastModified = file1Info.LastWriteTimeUtc,
                    Reason = MangaExistenceReason.SamePathDifferentHash
                });

            RepositoryMock.Setup(r => r.GetByIdAsync(1, It.IsAny<bool>()))
                .ReturnsAsync(new MangaDTO { MangaId = 1, FilePath = file1, Title = "Manga 1" });

            // Act
            var result = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert
            Assert.Equal(1, result.processed);

            // Verify that full processing occurred
            FileProcessingServiceMock.Verify(s => s.CalculateFileHashAsync(file1), Times.Once);
            RepositoryMock.Verify(r => r.FindExistingMangaInfoAsync("newhash", file1), Times.Once);
        }
    }
}
