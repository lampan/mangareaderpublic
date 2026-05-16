using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Enums;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerUpdateTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        private async Task<(Manga Manga, string? MetadataPath)> InvokeUpdateMangaEntityAsync(Manga manga, string filePath, string fileHash)
        {
            // Use reflection to call the private method
            var methodInfo = Scanner.GetType().GetMethod("UpdateMangaEntityAsync",
                BindingFlags.NonPublic | BindingFlags.Instance);

            if (methodInfo == null)
                throw new InvalidOperationException("UpdateMangaEntityAsync method not found");

            var task = (Task<(Manga Manga, string? MetadataPath)>)methodInfo.Invoke(Scanner, new object[] { manga, filePath, fileHash })!;
            return await task;
        }

        [Fact]
        public async Task UpdateMangaEntityAsync_ShouldUpdateBasicPropertiesAsync()
        {
            // Arrange
            var filePath = CreateTestFile("test-update.cbz");
            var fileHash = "update_hash_123";
            var fileSize = new FileInfo(filePath).Length;

            var manga = new Manga
            {
                MangaId = 1,
                Title = "Original Title",
                FilePath = "old/path.cbz",
                FileHash = "old_hash",
                FileSize = 1000,
                DateUpdated = DateTime.UtcNow.AddDays(-30),
                TotalPages = 5
            };

            // Setup archive service to analyze archive
            ArchiveServiceMock
                .Setup(a => a.AnalyzeArchiveAsync(filePath))
                .ReturnsAsync((10, null));

            // Act
            var (result, metadataPath) = await InvokeUpdateMangaEntityAsync(manga, filePath, fileHash);

            // Assert
            result.Should().BeSameAs(manga); // Should update the same instance
            result.FilePath.Should().Be(filePath);
            result.FileHash.Should().Be(fileHash);
            result.FileSize.Should().Be(fileSize);
            result.TotalPages.Should().Be(10);
            result.DateUpdated.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        }

        [Fact]
        public async Task UpdateMangaEntityAsync_ShouldDetectMetadataForDeferredProcessingAsync()
        {
            // Arrange
            var filePath = CreateTestFile("test-metadata.cbz");
            var fileHash = "metadata_hash";

            var manga = new Manga
            {
                MangaId = 7,
                Title = "Test Manga",
                FilePath = filePath,
                FileHash = "old_hash",
                MangaArtists = new List<MangaArtist>()
            };

            // Setup archive service to analyze archive
            ArchiveServiceMock
                .Setup(a => a.AnalyzeArchiveAsync(filePath))
                .ReturnsAsync((10, "info.json"));

            // Setup archive service to extract entry
            ArchiveServiceMock
                .Setup(a => a.ExtractEntryAsync(filePath, "info.json"))
                .ReturnsAsync(new MemoryStream());

            // Setup metadata reader to return metadata
            MangaMetadataReaderMock
                .Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>
                {
                    { "artist", "Metadata Artist" }
                });

            // Act
            var (result, metadataPath) = await InvokeUpdateMangaEntityAsync(manga, filePath, fileHash);

            // Should return metadata path, but artists should be empty until job runs
            metadataPath.Should().Be("info.json");
            result.MangaArtists.Should().BeEmpty();
        }
    }
}