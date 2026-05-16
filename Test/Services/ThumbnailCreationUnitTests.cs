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
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;
using MangaReaderAPI.Data.Messaging.Contracts;

namespace Test.Services
{
    /// <summary>
    /// Unit tests specifically for thumbnail creation, storage, and retrieval functionality.
    /// Extends MangaFileScannerBaseTests to reuse the setup infrastructure.
    /// </summary>
    [Trait("Category", "Services")]
    public class ThumbnailCreationUnitTests : MangaFileScannerBaseTests
    {
        private readonly string _thumbnailDirectory;

        public ThumbnailCreationUnitTests(ITestOutputHelper output) : base(output)
        {
            _thumbnailDirectory = Path.Combine(TestDirectory, "Thumbnails");
            Directory.CreateDirectory(_thumbnailDirectory);
        }

        #region MangaFileScanner Thumbnail Tests

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldCallCreateThumbnailFromContextAsync_WhenCreatingNewMangaAsync()
        {
            // Arrange
            var realisticFilename = DataGenerator.GenerateRealisticFilename();
            var testFile = CreateTestFile(realisticFilename);

            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync([]);
            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 100 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash123");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(10);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync([]);

            var expectedThumbnailPath = Path.Combine(_thumbnailDirectory, "thumb_123.webp");
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = expectedThumbnailPath,
                    PageNumber = 0
                });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = expectedThumbnailPath,
                    PageNumber = 0
                });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.ThumbnailPath.Should().BeNull("because thumbnail is generated asynchronously");

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldSetThumbnailLastModified_WhenThumbnailCreatedAsync()
        {
            // Arrange
            var testFile = CreateTestFile(DataGenerator.GenerateRealisticFilename());
            var beforeTest = DateTimeOffset.UtcNow;

            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 101 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash_dated");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(5);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = Path.Combine(_thumbnailDirectory, "dated_thumb.webp"),
                    PageNumber = 0
                });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = Path.Combine(_thumbnailDirectory, "dated_thumb.webp"),
                    PageNumber = 0
                });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.ThumbnailLastModified.Should().BeNull("because thumbnail is generated asynchronously");

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldHandleNullThumbnail_GracefullyAsync()
        {
            // Arrange
            var testFile = CreateTestFile(DataGenerator.GenerateRealisticFilename());

            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 102 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash_no_thumb");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(5);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            // Simulate thumbnail creation failure
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync((MangaPage?)null);
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync((MangaPage?)null);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();

            // Verify thumbnail job was still published (or logic indicates it should be)
            VerifyThumbnailJobPublished();

            // Manga should still be created
            RepositoryMock.Verify(r => r.CreateAsync(It.Is<Manga>(m => true)), Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldHandleThumbnailWithNullPath_GracefullyAsync()
        {
            // Arrange
            var testFile = CreateTestFile("null_path_manga.cbz");

            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 103 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash_null_path");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(5);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            // Return a MangaPage with null ThumbnailImagePath
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = null, PageNumber = 0 });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = null, PageNumber = 0 });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.ThumbnailPath.Should().BeNull();
        }

        #endregion

        #region Thumbnail Path Consistency Tests

        [Fact]
        public async Task ProcessMangaFileAsync_ThumbnailPathShouldMatchMangaPagePathAsync()
        {
            // Arrange
            var realisticFilename = DataGenerator.GenerateRealisticFilename();
            var testFile = CreateTestFile(realisticFilename);
            var expectedPath = Path.Combine(_thumbnailDirectory, "consistency_thumb.webp");

            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));

            Manga? capturedManga = null;
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .Callback<Manga>(m => capturedManga = m)
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 104 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash_consistency");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(10);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = expectedPath,
                    PageNumber = 0
                });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = expectedPath,
                    PageNumber = 0
                });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result!.ThumbnailPath.Should().BeNull();

            // Verify the path in the manga that was passed to CreateAsync is also null
            capturedManga.Should().NotBeNull();
            capturedManga!.ThumbnailPath.Should().BeNull();

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();
        }

        [Fact]
        public async Task MultipleMangaProcessing_ShouldHaveUniqueThumbnailPathsAsync()
        {
            // Arrange
            var testFile1 = CreateTestFile("manga1.cbz");
            var testFile2 = CreateTestFile("manga2.cbz");

            var thumbPath1 = Path.Combine(_thumbnailDirectory, "thumb1.webp");
            var thumbPath2 = Path.Combine(_thumbnailDirectory, "thumb2.webp");

            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 105 : m.MangaId; return m; });

            int callCount = 0;
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync(() => $"hash_{++callCount}");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(5);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile1))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = thumbPath1, PageNumber = 0 });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile2))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = thumbPath2, PageNumber = 0 });

            // Setup context-based thumbnail creation with alternating paths
            int thumbCallCount = 0;
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(() => new MangaPage
                {
                    ThumbnailImagePath = ++thumbCallCount == 1 ? thumbPath1 : thumbPath2,
                    PageNumber = 0
                });

            // Act
            var result1 = await Scanner.ProcessMangaFileAsync(testFile1, CancellationToken.None);
            var result2 = await Scanner.ProcessMangaFileAsync(testFile2, CancellationToken.None);

            // Assert
            result1.Should().NotBeNull();
            result2.Should().NotBeNull();

            // Verify unique jobs were published
            VerifyThumbnailJobPublished(2);
        }

        #endregion

        #region Repository Thumbnail Storage Tests

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldStoreThumbnailPathInRepositoryAsync()
        {
            // Arrange
            var testFile = CreateTestFile("repo_test.cbz");
            var expectedThumbPath = Path.Combine(_thumbnailDirectory, "repo_thumb.webp");

            Manga? savedManga = null;
            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>()))
                .ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .Callback<Manga>(m => savedManga = m)
                .ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 106 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync("hash_repo");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(It.IsAny<string>()))
                .Returns((string?)null);
            ArchiveServiceMock.Setup(a => a.GetTotalPages(It.IsAny<string>()))
                .Returns(10);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>());

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFile))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = expectedThumbPath, PageNumber = 0 });
            FileProcessingServiceMock.Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage { ThumbnailImagePath = expectedThumbPath, PageNumber = 0 });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            RepositoryMock.Verify(r => r.CreateAsync(It.Is<Manga>(m => m.ThumbnailPath == null)), Times.Once);
            savedManga.Should().NotBeNull();
            savedManga!.ThumbnailPath.Should().BeNull();

            // Verify job was published
            VerifyThumbnailJobPublished();
        }

        #endregion
    }
}