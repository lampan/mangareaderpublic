using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;
using MangaReaderAPI.Data.Messaging.Contracts;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerBasicTests : MangaFileScannerBaseTests
    {
        public MangaFileScannerBasicTests(ITestOutputHelper output) : base(output)
        {
        }

        [Fact]
        public async Task ScanDirectoryAsync_ShouldFindMangaFilesAsync()
        {
            // Arrange
            var testFilePath1 = CreateTestFile(DataGenerator.GenerateRealisticFilename());
            var testFilePath2 = CreateTestFile(DataGenerator.GenerateRealisticFilename());
            var nonMangaFilePath = CreateTestFile("not-manga.txt");

            // Setup repository to return empty list for hash search (indicating no existing manga)
            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync([]);

            // Setup repository to return the created manga
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 200 : m.MangaId; return m; });

            // Setup file processing service
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync(DataGenerator.Faker.Random.Hash());

            // Setup metadata reader to return empty metadata (no metadata file in archive)
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync([]);

            // Setup archive service to return no metadata file
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string)null);

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());

            // Act
            var result = await Scanner.ScanDirectoryAsync(TestDirectory, CancellationToken.None);

            // Assert
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Information,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Starting scan of directory")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);

            Assert.Equal(2, result.processed);
            Assert.Equal(2, result.added);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldReturnNull_WhenFileDoesNotExist()
        {
            // Arrange
            var nonExistentFile = Path.Combine(TestDirectory, "nonexistent.cbz");

            // Act
            var result = await Scanner.ProcessMangaFileAsync(nonExistentFile, CancellationToken.None);

            // Assert
            result.Should().BeNull();

            // Verify warning was logged
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("File not found")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldReturnNull_WhenFileExtensionIsNotSupported()
        {
            // Arrange
            var unsupportedFile = CreateTestFile("test.txt");

            // Act
            var result = await Scanner.ProcessMangaFileAsync(unsupportedFile, CancellationToken.None);

            // Assert
            result.Should().BeNull();

            // Verify debug message was logged
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Warning,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString().Contains("Unsupported file extension")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception, string>>()),
                Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldCreateManga_WhenFileIsValid()
        {
            // Arrange
            var realisticFilename = DataGenerator.GenerateRealisticFilename();
            var testFile = CreateTestFile(realisticFilename);
            var expectedHash = DataGenerator.Faker.Random.Hash();

            // Set up repository to return no existing manga
            RepositoryMock
                .Setup(r => r.SearchByFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync(new List<MangaDTO>());

            RepositoryMock
                .Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));

            // Set up repository to return empty list for GetAllAsync
            RepositoryMock
                .Setup(r => r.GetAllAsync(It.IsAny<bool>()))
                .ReturnsAsync(new List<MangaDTO>());

            // Set up repository to return the created manga
            RepositoryMock
                .Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) =>
                {
                    m.MangaId = m.MangaId == 0 ? 201 : m.MangaId;
                    Output.WriteLine($"CreateAsync called with manga: Title={m.Title}, FilePath={m.FilePath}");
                    return m;
                });

            // Set up file processing service
            FileProcessingServiceMock
                .Setup(s => s.CalculateFileHashAsync(testFile))
                .ReturnsAsync(expectedHash);

            // Setup archive service to return no metadata file (no filename parsing anymore)
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(testFile))
                .Returns((string)null);

            // Setup metadata reader to return empty metadata (no metadata extraction from filename)
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            var thumbPath = Path.Combine(TestDirectory, "thumbnail.webp");
            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = thumbPath,
                    PageNumber = 0
                });

            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = thumbPath,
                    PageNumber = 0
                });

            // Set up archive service to return 1 page
            ArchiveServiceMock
                .Setup(a => a.GetTotalPages(testFile))
                .Returns(1);

            ArchiveServiceMock
                .Setup(a => a.AnalyzeArchiveAsync(testFile))
                .ReturnsAsync((1, (string)null));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.Title.Should().Be(Path.GetFileNameWithoutExtension(realisticFilename));
            result.FilePath.Should().Be(testFile);
            result.TotalPages.Should().Be(1);

            // Since filename parsing is removed, these collections should be empty or minimal
            result.MangaSeries.Should().NotBeNull();
            result.MangaSeries.Should().BeEmpty(); // No longer parses series from filename

            result.MangaGroups.Should().NotBeNull();
            result.MangaGroups.Should().BeEmpty(); // No longer parses groups from filename

            result.MangaTags.Should().NotBeNull();
            result.MangaTags.Should().BeEmpty(); // No longer parses tags from filename

            result.MangaArtists.Should().NotBeNull();
            result.MangaArtists.Should().BeEmpty(); // No longer parses artists from filename

            result.ThumbnailPath.Should().BeNull();

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();

            // Verify repository was called
            RepositoryMock.Verify(
                r => r.CreateAsync(It.IsAny<Manga>()),
                Times.Once);
        }
    }
}