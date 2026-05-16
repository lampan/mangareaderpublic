using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;
using MangaReaderAPI.Data.Messaging.Contracts;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerDuplicateTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ProcessMangaFileAsync_ShouldDetect_SameHashDifferentPathAsync()
        {
            // Arrange
            var filePath1 = CreateTestFile("manga1.cbz");
            var filePath2 = CreateTestFile("manga2.cbz"); // CreateTestFile handles archive extensions automatically
            var fileHash = "same_hash_123";

            // Setup file processing service to calculate same hash for both files
            FileProcessingServiceMock
                .Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync(fileHash);

            // Setup archive service to return no metadata file
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string)null);

            // Setup metadata reader to return empty metadata
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync([]);

            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());

            // Setup repository to return manga with same hash at different path
            var existingManga = new MangaDTO
            {
                MangaId = 1,
                Title = "Test Manga",
                FilePath = filePath1,
                FileHash = fileHash
            };

            RepositoryMock
                .Setup(r => r.FindExistingMangaInfoAsync(fileHash, filePath2))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = existingManga.MangaId,
                    ExistingFilePath = existingManga.FilePath,
                    ExistingFileHash = existingManga.FileHash,
                    ThumbnailPath = "exists.jpg",
                    ExistingFileSize = new FileInfo(filePath2).Length,
                    ExistingLastModified = new FileInfo(filePath2).LastWriteTimeUtc,
                    Reason = MangaExistenceReason.SameHashDifferentPath
                });

            RepositoryMock
                .Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 301 : m.MangaId; return m; });

            // Setup GetByIdAsync to return the existing manga DTO
            RepositoryMock
                .Setup(r => r.GetByIdAsync(existingManga.MangaId, It.IsAny<bool>()))
                .ReturnsAsync(existingManga);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(filePath2, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.FilePath.Should().Be(filePath2);
            result.FileHash.Should().Be(fileHash);

            // Verify log message about duplicate content
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("Found duplicate content at different path")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.AtLeastOnce);

            // Verify CreateAsync was called (meaning a new entry was created)
            RepositoryMock.Verify(r => r.CreateAsync(It.IsAny<Manga>()), Times.Once);

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldSkip_SameHashSamePath_WithoutForceUpdateAsync()
        {
            // Arrange
            var filePath = CreateTestFile("duplicate.cbz");
            var fileHash = "duplicate_hash_456";

            // Setup file processing service
            FileProcessingServiceMock
                .Setup(s => s.CalculateFileHashAsync(filePath))
                .ReturnsAsync(fileHash);

            // Setup repository to return manga with same hash and same path
            var existingManga = new MangaDTO
            {
                MangaId = 2,
                Title = "Existing Manga",
                FilePath = filePath,
                FileHash = fileHash
            };

            RepositoryMock
                .Setup(r => r.FindExistingMangaInfoAsync(fileHash, filePath))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = existingManga.MangaId,
                    ExistingFilePath = existingManga.FilePath,
                    ExistingFileHash = existingManga.FileHash,
                    ThumbnailPath = "has_thumbnail.jpg",
                    CategoryId = 1, // Must set to avoid triggering missingCategory update path
                    ExistingFileSize = new FileInfo(filePath).Length,
                    ExistingLastModified = new FileInfo(filePath).LastWriteTimeUtc,
                    Reason = MangaExistenceReason.ExactMatch
                });

            // Setup GetByIdAsync for skip branch 
            RepositoryMock
                .Setup(r => r.GetByIdAsync(existingManga.MangaId, It.IsAny<bool>()))
                .ReturnsAsync(existingManga);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(filePath, forceUpdate: false, cancellationToken: CancellationToken.None);

            // Assert
            result.Should().BeNull();

            // Verify log message about skipping
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("Skipping existing manga")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.AtLeastOnce);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldUpdate_SameHashSamePath_WithForceUpdateAsync()
        {
            // Arrange
            var filePath = CreateTestFile("update_me.cbz");
            var fileHash = "update_hash_789";

            // Setup file processing service
            FileProcessingServiceMock
                .Setup(s => s.CalculateFileHashAsync(filePath))
                .ReturnsAsync(fileHash);

            // Setup archive service to return no metadata file
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string)null);

            // Setup metadata reader to return empty metadata
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());

            // Setup existing manga
            var existingMangaDTO = new MangaDTO
            {
                MangaId = 3,
                Title = "Old Title", // This title should NOT change during update
                FilePath = filePath,
                FileHash = fileHash
            };

            // Setup repository to return manga with same hash and same path
            RepositoryMock
                .Setup(r => r.FindExistingMangaInfoAsync(fileHash, filePath))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = existingMangaDTO.MangaId,
                    ExistingFilePath = existingMangaDTO.FilePath,
                    ExistingFileHash = existingMangaDTO.FileHash,
                    ThumbnailPath = "has_thumbnail.jpg",
                    ExistingFileSize = new FileInfo(filePath).Length,
                    ExistingLastModified = new FileInfo(filePath).LastWriteTimeUtc,
                    Reason = MangaExistenceReason.ExactMatch
                });

            // Setup repository to return the full manga entity
            RepositoryMock
                .Setup(r => r.GetByIdAsync(It.Is<int>(id => id == existingMangaDTO.MangaId), It.IsAny<bool>()))
                .ReturnsAsync(existingMangaDTO);

            // Setup repository to update the manga
            RepositoryMock
                .Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns((Manga m) => Task.FromResult(m));

            // Setup archive service to return page count
            ArchiveServiceMock
                .Setup(a => a.GetTotalPages(filePath))
                .Returns(10);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(filePath, forceUpdate: true, cancellationToken: CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.MangaId.Should().Be(existingMangaDTO.MangaId);
            result.Title.Should().Be("Old Title"); // Title should remain unchanged during update
            result.FilePath.Should().Be(filePath);
            result.FileHash.Should().Be(fileHash);

            // Verify log message about updating
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("Updated manga")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.AtLeastOnce);

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WhenHashMatchesButFilesDiffer_ShouldFallbackToFullMd5Async()
        {
            // Arrange
            var filePath1 = Path.Combine(TestDirectory, "collision_existing.cbz");
            var filePath2 = Path.Combine(TestDirectory, "collision_new.cbz");
            await File.WriteAllBytesAsync(filePath1, Enumerable.Repeat((byte)0x11, 1024 * 1024).ToArray());
            await File.WriteAllBytesAsync(filePath2, Enumerable.Repeat((byte)0x77, 1024 * 1024).ToArray());

            const string mockedFastHash = "same_hash_123";
            FileProcessingServiceMock
                .Setup(s => s.CalculateFileHashAsync(filePath2))
                .ReturnsAsync(mockedFastHash);

            RepositoryMock
                .Setup(r => r.FindExistingMangaInfoAsync(mockedFastHash, filePath2))
                .ReturnsAsync(new MangaExistenceInfo
                {
                    MangaId = 1,
                    ExistingFilePath = filePath1,
                    ExistingFileHash = mockedFastHash,
                    ThumbnailPath = "exists.jpg",
                    ExistingFileSize = new FileInfo(filePath2).Length,
                    ExistingLastModified = new FileInfo(filePath2).LastWriteTimeUtc,
                    Reason = MangaExistenceReason.SameHashDifferentPath
                });

            RepositoryMock
                .Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) =>
                {
                    m.MangaId = 999;
                    return m;
                });

            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>())).Returns((string?)null);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync([]);
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>())).ReturnsAsync(new MangaPage());

#pragma warning disable CA5351 // Do Not Use Broken Cryptographic Algorithms
            var expectedFullMd5 = Convert.ToHexStringLower(System.Security.Cryptography.MD5.HashData(await File.ReadAllBytesAsync(filePath2)));
#pragma warning restore CA5351

            // Act
            var result = await Scanner.ProcessMangaFileAsync(filePath2, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.FileHash.Should().Be(expectedFullMd5);
            result.FileHash.Should().NotBe(mockedFastHash);
        }
    }
}
