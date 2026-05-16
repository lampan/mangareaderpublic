using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Enums;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Moq;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class ArchiveServiceTests : IDisposable
    {
        private readonly ArchiveService _archiveService;
        private readonly Mock<ILogger<ArchiveService>> _loggerMock;
        private readonly ITestOutputHelper _output;
        private readonly string _testDirectory;
        private readonly MangaTestDataGenerator _dataGenerator;

        public ArchiveServiceTests(ITestOutputHelper output)
        {
            _output = output;
            _loggerMock = new Mock<ILogger<ArchiveService>>();
            _archiveService = new ArchiveService(_loggerMock.Object);
            _dataGenerator = new MangaTestDataGenerator();

            // Create a test directory for file operations
            _testDirectory = Path.Combine(Path.GetTempPath(), "ArchiveServiceTests", Guid.NewGuid().ToString());
            Directory.CreateDirectory(_testDirectory);
        }

        public void Dispose()
        {
            // Clean up test files
            if (Directory.Exists(_testDirectory))
            {
                Directory.Delete(_testDirectory, true);
            }
        }

        #region GetTotalPages Tests

        [Fact]
        public void GetTotalPages_WithValidZipArchive_ShouldReturnCorrectCount()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);

            // Act
            var pageCount = _archiveService.GetTotalPages(zipPath);

            // Assert
            pageCount.Should().Be(3);
        }

        [Fact]
        public void GetTotalPages_WithEmptyZipArchive_ShouldReturnZero()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(0);

            // Act
            var pageCount = _archiveService.GetTotalPages(zipPath);

            // Assert
            pageCount.Should().Be(0);
        }

        [Fact]
        public void GetTotalPages_WithNonExistentFile_ShouldReturnZero()
        {
            // Arrange
            var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.zip");

            // Act
            var pageCount = _archiveService.GetTotalPages(nonExistentPath);

            // Assert
            pageCount.Should().Be(0);
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => true),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()),
                Times.Once);
        }

        [Fact]
        public void GetTotalPages_WithInvalidPath_ShouldReturnZero()
        {
            // Act
            var pageCount = _archiveService.GetTotalPages(string.Empty);

            // Assert
            pageCount.Should().Be(0);
        }

        #endregion

        #region GetEntries Tests

        [Fact]
        public void GetEntries_WithValidZipArchive_ShouldReturnAllEntries()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);

            // Act
            var entries = _archiveService.GetEntries(zipPath);

            // Assert
            entries.Should().HaveCount(3);
            entries.Should().Contain("image1.jpg");
            entries.Should().Contain("image2.jpg");
            entries.Should().Contain("image3.jpg");
        }

        [Fact]
        public void GetEntries_WithEmptyZipArchive_ShouldReturnEmptyList()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(0);

            // Act
            var entries = _archiveService.GetEntries(zipPath);

            // Assert
            entries.Should().BeEmpty();
        }

        [Fact]
        public void GetEntries_WithNonExistentFile_ShouldReturnEmptyList()
        {
            // Arrange
            var nonExistentPath = Path.Combine(_testDirectory, "nonexistent.zip");

            // Act
            var entries = _archiveService.GetEntries(nonExistentPath);

            // Assert
            entries.Should().BeEmpty();
            _loggerMock.Verify(
                x => x.Log(
                    LogLevel.Error,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => true),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()),
                Times.Once);
        }

        #endregion

        #region GetImageEntries Tests

        [Fact]
        public void GetImageEntries_WithMixedContent_ShouldReturnOnlyImageEntries()
        {
            // Arrange
            var zipPath = CreateTestMixedArchive();

            // Act
            var imageEntries = _archiveService.GetImageEntries(zipPath);

            // Assert
            imageEntries.Should().HaveCount(3);
            imageEntries.Should().Contain("image1.jpg");
            imageEntries.Should().Contain("image2.png");
            imageEntries.Should().Contain("image3.jpeg");
            imageEntries.Should().NotContain("info.txt");
            imageEntries.Should().NotContain("metadata.json");
        }

        [Fact]
        public void GetImageEntries_WithNoImageContent_ShouldReturnEmptyList()
        {
            // Arrange
            var zipPath = CreateTestNonImageArchive();

            // Act
            var imageEntries = _archiveService.GetImageEntries(zipPath);

            // Assert
            imageEntries.Should().BeEmpty();
        }

        #endregion

        #region ExtractEntryAsync Tests

        [Fact]
        public async Task ExtractEntryAsync_WithValidEntry_ShouldReturnEntryStream()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);
            var entryPath = "image2.jpg";

            // Act
            var stream = await _archiveService.ExtractEntryAsync(zipPath, entryPath);

            // Assert
            stream.Should().NotBeNull();
            using var reader = new StreamReader(stream);
            var content = await reader.ReadToEndAsync();
            content.Should().Be($"Test image content for {entryPath}");
        }

        [Fact]
        public async Task ExtractEntryAsync_WithNonExistentEntry_ShouldThrowException()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);
            var entryPath = "nonexistent.jpg";

            // Act & Assert
            await Assert.ThrowsAsync<FileNotFoundException>(() =>
                _archiveService.ExtractEntryAsync(zipPath, entryPath));
        }

        [Fact]
        public async Task ExtractEntryAsync_WithInvalidArchive_ShouldThrowException()
        {
            // Arrange
            var invalidPath = Path.Combine(_testDirectory, "invalid.txt");
            File.WriteAllText(invalidPath, "This is not a zip file");

            // Act & Assert
            await Assert.ThrowsAsync<NotSupportedException>(() =>
                _archiveService.ExtractEntryAsync(invalidPath, "anyentry.jpg"));
        }

        #endregion

        #region ExtractEntryToFileAsync Tests

        [Fact]
        public async Task ExtractEntryToFileAsync_WithValidEntry_ShouldExtractToFile()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);
            var entryPath = "image1.jpg";
            var destinationPath = Path.Combine(_testDirectory, "extracted_image.jpg");

            // Act
            var result = await _archiveService.ExtractEntryToFileAsync(zipPath, entryPath, destinationPath);

            // Assert
            result.Should().BeTrue();
            File.Exists(destinationPath).Should().BeTrue();
            var content = await File.ReadAllTextAsync(destinationPath);
            content.Should().Be($"Test image content for {entryPath}");
        }

        [Fact]
        public async Task ExtractEntryToFileAsync_WithNonExistentEntry_ShouldReturnFalse()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);
            var entryPath = "nonexistent.jpg";
            var destinationPath = Path.Combine(_testDirectory, "extracted_image.jpg");

            // Act
            var result = await _archiveService.ExtractEntryToFileAsync(zipPath, entryPath, destinationPath);

            // Assert
            result.Should().BeFalse();
            File.Exists(destinationPath).Should().BeFalse();
        }

        #endregion

        #region FindMetadataFile Tests

        [Fact]
        public void FindMetadataFile_WithMetadataFile_ShouldReturnMetadataPath()
        {
            // Arrange
            var zipPath = CreateArchiveWithMetadata("metadata.json");

            // Act
            var metadataPath = _archiveService.FindMetadataFile(zipPath);

            // Assert
            metadataPath.Should().Be("metadata.json");
        }

        [Fact]
        public void FindMetadataFile_WithInfoFile_ShouldReturnInfoPath()
        {
            // Arrange
            var zipPath = CreateArchiveWithMetadata("info.yaml");

            // Act
            var metadataPath = _archiveService.FindMetadataFile(zipPath);

            // Assert
            metadataPath.Should().Be("info.yaml");
        }

        [Fact]
        public void FindMetadataFile_WithNoMetadataFile_ShouldReturnNull()
        {
            // Arrange
            var zipPath = CreateTestZipArchive(3);

            // Act
            var metadataPath = _archiveService.FindMetadataFile(zipPath);

            // Assert
            metadataPath.Should().BeNull();
        }

        #endregion

        #region Helper Methods

        private string CreateTestZipArchive(int imageCount)
        {
            var fileName = _dataGenerator.GenerateRealisticFilename();
            var zipPath = Path.Combine(_testDirectory, $"test_archive_{Guid.NewGuid()}_{fileName}.zip");

            using (var zipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                for (int i = 1; i <= imageCount; i++)
                {
                    var entryName = $"image{i}.jpg";
                    var entry = zipArchive.CreateEntry(entryName);

                    using var writer = new StreamWriter(entry.Open());
                    writer.Write($"Test image content for {entryName}");
                }
            }

            return zipPath;
        }

        private string CreateTestMixedArchive()
        {
            var fileName = _dataGenerator.GenerateRealisticFilename();
            var zipPath = Path.Combine(_testDirectory, $"mixed_archive_{Guid.NewGuid()}_{fileName}.zip");

            using (var zipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                // Add image files
                var imageEntries = new[] { "image1.jpg", "image2.png", "image3.jpeg" };
                foreach (var entryName in imageEntries)
                {
                    var entry = zipArchive.CreateEntry(entryName);
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write($"Test image content for {entryName}");
                }

                // Add non-image files
                var entry1 = zipArchive.CreateEntry("info.txt");
                using (var writer = new StreamWriter(entry1.Open()))
                {
                    writer.Write("Test info content");
                }

                var entry2 = zipArchive.CreateEntry("metadata.json");
                using (var writer = new StreamWriter(entry2.Open()))
                {
                    writer.Write("{ \"title\": \"Test manga\" }");
                }
            }

            return zipPath;
        }

        private string CreateTestNonImageArchive()
        {
            var fileName = _dataGenerator.GenerateRealisticFilename();
            var zipPath = Path.Combine(_testDirectory, $"nonimage_archive_{Guid.NewGuid()}_{fileName}");

            using (var zipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                var entry1 = zipArchive.CreateEntry("info.txt");
                using (var writer = new StreamWriter(entry1.Open()))
                {
                    writer.Write("Test info content");
                }

                var entry2 = zipArchive.CreateEntry("metadata.json");
                using (var writer = new StreamWriter(entry2.Open()))
                {
                    writer.Write("{ \"title\": \"Test manga\" }");
                }
            }

            return zipPath;
        }

        private string CreateArchiveWithMetadata(string metadataFileName)
        {
            var fileName = _dataGenerator.GenerateRealisticFilename();
            var zipPath = Path.Combine(_testDirectory, $"metadata_archive_{Guid.NewGuid()}_{fileName}");

            using (var zipArchive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                // Add image files
                for (int i = 1; i <= 3; i++)
                {
                    var entryName = $"image{i}.jpg";
                    var entry = zipArchive.CreateEntry(entryName);
                    using var writer = new StreamWriter(entry.Open());
                    writer.Write($"Test image content for {entryName}");
                }

                // Add metadata file
                var metadataEntry = zipArchive.CreateEntry(metadataFileName);
                using var metadataWriter = new StreamWriter(metadataEntry.Open());
                metadataWriter.Write("{ \"title\": \"Test manga\" }");
            }

            return zipPath;
        }

        #endregion
    }
}