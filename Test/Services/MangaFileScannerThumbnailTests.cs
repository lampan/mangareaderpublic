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
using MangaReaderAPI.Data.Messaging.Contracts;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerThumbnailTests : MangaFileScannerBaseTests
    {
        public MangaFileScannerThumbnailTests(ITestOutputHelper output) : base(output)
        {
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldNotAddMangaPage_WhenThumbnailPathIsNullAsync()
        {
            // Arrange
            var testFile = CreateTestFile("Test Manga v01 (2023).cbz");

            // Setup repository defaults
            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>())).ReturnsAsync(new List<MangaDTO>());
            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<bool>())).ReturnsAsync(new List<MangaDTO>());
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>())).ReturnsAsync((Manga m) => { m.MangaId = m.MangaId == 0 ? 300 : m.MangaId; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFile)).ReturnsAsync("testhash123");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(testFile)).Returns((string)null);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>())).ReturnsAsync(new Dictionary<string, object>());

            // SIMULATE FAILURE: CreateThumbnailAsync returns a page with NULL path (like happened with SkiaSharp error)
            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = null,
                    PageNumber = 0
                });
            FileProcessingServiceMock
                .Setup(s => s.CreateThumbnailFromContextAsync(It.IsAny<MangaReaderAPI.Services.ArchiveContext>()))
                .ReturnsAsync(new MangaPage
                {
                    ThumbnailImagePath = null,
                    PageNumber = 0
                });

            ArchiveServiceMock.Setup(a => a.GetTotalPages(testFile)).Returns(10);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.ThumbnailPath.Should().BeNull();

            // CRITICAL ASSERTION: The bug fix should prevent adding this page
            // result.MangaPages is initialized in the method, so check if it's empty or null
            result.MangaPages?.Should().BeEmpty("MangaPages should be empty because thumbnail path was null");
        }

        [Fact]
        public async Task ProcessMangaFileAsync_ShouldPublishThumbnailJobAsync()
        {
            // Arrange
            var testFile = CreateTestFile("Test Manga Valid (2023).cbz");

            // Setup repository defaults
            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>())).ReturnsAsync(new List<MangaDTO>());
            RepositoryMock.Setup(r => r.ExistsByHashOrPathAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<bool>())).ReturnsAsync((false, null));
            RepositoryMock.Setup(r => r.GetAllAsync(It.IsAny<bool>())).ReturnsAsync(new List<MangaDTO>());
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>())).ReturnsAsync((Manga m) => { m.MangaId = 123; return m; });

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFile)).ReturnsAsync("testhash456");
            ArchiveServiceMock.Setup(a => a.FindMetadataFile(testFile)).Returns((string)null);
            MangaMetadataReaderMock.Setup(r => r.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>())).ReturnsAsync(new Dictionary<string, object>());

            ArchiveServiceMock.Setup(a => a.GetTotalPages(testFile)).Returns(10);

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFile, CancellationToken.None);

            // Assert
            result.Should().NotBeNull();
            result.ThumbnailPath.Should().BeNull("because thumbnail is generated asynchronously");

            // Verify thumbnail job was published
            VerifyThumbnailJobPublished();

            result.MangaPages.Should().BeEmpty("MangaPages should be empty synchronously");
        }
    }
}