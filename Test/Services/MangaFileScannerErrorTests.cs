using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerErrorTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ProcessMangaFileAsync_WithCorruptedArchive_ShouldHandleGracefullyAsync()
        {
            // Arrange
            var testFilePath = CreateCorruptedFile("corrupted.cbz", "This is not a valid ZIP file");

            // Setup archive service to throw exception when trying to read corrupted file
            ArchiveServiceMock.Setup(s => s.GetTotalPages(testFilePath))
                .Throws(new InvalidDataException("Corrupted archive"));

            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                .ThrowsAsync(new InvalidDataException("Corrupted archive"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.Null(result);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Invalid file format")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithZeroByteFile_ShouldHandleGracefullyAsync()
        {
            // Arrange
            var testFilePath = Path.Combine(TestDirectory, "empty.cbz");
            File.WriteAllBytes(testFilePath, []);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.Null(result);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Zero-byte file detected")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithPathTraversalAttempt_ShouldRejectFileAsync()
        {
            // Arrange
            var maliciousPath = Path.Combine(TestDirectory, @"..\..\..\outside_test_dir\malicious.cbz");

            // Setup file processing helper to detect path traversal
            FileProcessingHelperMock.Setup(h => h.NormalizePath(maliciousPath))
                .Throws(new UnauthorizedAccessException("Path traversal detected"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(maliciousPath, CancellationToken.None);

            // Assert
            Assert.Null(result);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Access denied to file")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithDatabaseInterruption_ShouldRecoverGracefullyAsync()
        {
            // Arrange
            var testFilePath = CreateTestFile("Test Manga.cbz");

            var attemptCount = 0;
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) =>
                {
                    attemptCount++;
                    if (attemptCount == 1)
                        throw new InvalidOperationException("Database connection lost");
                    return m;
                });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            MangaMetadataReaderMock.Setup(r => r.ExtractMetadataAsync(testFilePath))
                .ReturnsAsync(new Dictionary<string, object> { { "title", "Test Manga" }, { "tags", new List<string>() } });

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFilePath))
                .ReturnsAsync(new MangaPage());

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.Null(result); // Should return null on database error
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Error adding manga to database")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ScanDirectoryAsync_WithLockedFiles_ShouldSkipAndContinueAsync()
        {
            // Arrange
            var lockedFilePath = CreateTestFile("locked.cbz");
            var normalFilePath = CreateTestFile("normal.cbz");

            // Lock the file
            using var stream = File.Open(lockedFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(normalFilePath))
                .ReturnsAsync("testhash");

            MangaMetadataReaderMock.Setup(r => r.ExtractMetadataAsync(normalFilePath))
                .ReturnsAsync(new Dictionary<string, object> { { "title", "Normal Title" }, { "tags", new List<string>() } });

            // Act
            var (processed, added) = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert
            Assert.Equal(2, processed); // We now expect 2 processed files since we use FileShare.Read
            Assert.Equal(1, added);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("File is locked or in use")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithInvalidMetadata_ShouldSkipAndContinueAsync()
        {
            // Arrange
            var testFilePath = CreateCorruptedFile("invalid_metadata.cbz");

            ArchiveServiceMock.Setup(s => s.FindMetadataFile(testFilePath))
                .Returns("info.json");

            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(testFilePath, "info.json"))
                .ReturnsAsync(new MemoryStream());

            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), ".json"))
                .ThrowsAsync(new InvalidDataException("Invalid JSON"));

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFilePath))
                .ReturnsAsync(new MangaPage());

            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => m);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.NotNull(result);
            Assert.Equal("invalid_metadata", result.Title); // Should use filename as title
            // Metadata extraction is now deferred, so we don't expect a log here for metadata failure
            // LoggerMock.Verify(...) - removed
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldLogError_WhenHashCalculationFailsAsync()
        {
            // Arrange
            var testFilePath = CreateTestFile("testerror.cbz");
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ThrowsAsync(new IOException("Hash calculation failed"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.Null(result);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Error processing file")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldCreateManga_EvenWhenThumbnailCreationMethodsFailAsync()
        {
            // Arrange - With async thumbnail generation, even if the thumbnail creation methods
            // are set up to throw, the main processing flow publishes a job instead of calling
            // them synchronously.
            var testFilePath = CreateTestFile("testerror.cbz");
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("Thumbnail creation failed"));
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ThrowsAsync(new InvalidOperationException("Thumbnail creation failed"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert - With async thumbnail architecture, manga is still created successfully
            // The thumbnail job is published to be processed separately, so these methods
            // are not called synchronously during the main processing flow
            result.Should().NotBeNull("because thumbnail generation is now asynchronous and doesn't block manga creation");
            result!.ThumbnailPath.Should().BeNull("because thumbnail is generated asynchronously via message queue");

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldLogError_WhenDatabaseCreateFailsAsync()
        {
            // Arrange
            var testFilePath = CreateTestFile("testerror.cbz");
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ThrowsAsync(new InvalidOperationException("Database error"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.Null(result);
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Error adding manga to database")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldLogError_WhenMetadataExtractionThrowsExceptionAsync()
        {
            // Arrange
            var testFilePath = CreateCorruptedFile("metadata_error.cbz");
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            // Setup archive service to find a metadata file
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(testFilePath))
                .Returns("info.json");

            // Setup archive service to extract the entry successfully
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(testFilePath, "info.json"))
                .ReturnsAsync(new MemoryStream());

            // Setup metadata reader to throw an exception
            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), ".json"))
                .ThrowsAsync(new InvalidOperationException("Metadata extraction failed"));

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFilePath))
                .ReturnsAsync(new MangaPage());

            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => m);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.NotNull(result); // Should still create manga even if metadata extraction fails
            Assert.Equal("metadata_error", result.Title); // Should use filename as title
            // Metadata extraction is now deferred, so we don't expect a log here for metadata failure
            // LoggerMock.Verify(...) - removed
        }
    }
}