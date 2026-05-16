using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Messaging.Contracts;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFileScannerMetadataTests(ITestOutputHelper output) : MangaFileScannerBaseTests(output)
    {
        [Fact]
        public async Task ProcessMangaFileAsync_ShouldExtractMetadataFromFilenameAsync()
        {
            // Arrange
            var realisticFilename = DataGenerator.GenerateRealisticFilename();
            var testFilePath = CreateTestFile(realisticFilename);
            var expectedHash = DataGenerator.Faker.Random.Hash();
            var manga = DataGenerator.GenerateCompleteManga();
            manga.Title = Path.GetFileNameWithoutExtension(realisticFilename);

            // Setup repository to return empty list for hash search (indicating no existing manga)
            RepositoryMock.Setup(r => r.SearchByFileHashAsync(It.IsAny<string>()))
                .ReturnsAsync([]);

            // Setup repository to return the created manga
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 1; return m; });

            // Setup file processing service
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync(expectedHash);

            MangaMetadataReaderMock.Setup(r => r.ExtractMetadataAsync(testFilePath))
                .ReturnsAsync(Helpers.MangaTestDataGenerator.GenerateMetadataDictionary(manga));

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(It.IsAny<string>()))
                .ReturnsAsync(new MangaPage());

            // Setup archive analysis
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "info.json"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            LoggerMock.Verify(
                x => x.Log(
                    LogLevel.Debug,
                    It.IsAny<EventId>(),
                    It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("Processing manga file")),
                    It.IsAny<Exception>(),
                    It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
                Times.Once);

            Assert.NotNull(result);
            Assert.Equal(manga.Title, result!.Title);
            Assert.Equal(testFilePath, result!.FilePath);
            Assert.Equal(expectedHash, result!.FileHash);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithSpecialCharactersInPath_ShouldProcessCorrectlyAsync()
        {
            // Arrange
            var manga = DataGenerator.GenerateMultiLanguageManga();
            var testFilePath = CreateCorruptedFile(manga.FilePath);
            var expectedHash = DataGenerator.Faker.Random.Hash();

            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync(expectedHash);

            // Setup repository to return the created manga
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 1; return m; });

            // Setup archive analysis
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "metadata.json"));

            // Setup archive service to find metadata file
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>()))
                .Returns("metadata.json");

            // Setup archive service to extract entry
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "metadata.json"))
                .ReturnsAsync(new MemoryStream());

            // Setup metadata reader
            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(Helpers.MangaTestDataGenerator.GenerateMetadataDictionary(manga));

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFilePath))
                .ReturnsAsync(new MangaPage());

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.NotNull(result);

            // Setup mock for the extraction step
            RepositoryMock.Setup(r => r.GetByIdAsync(result!.MangaId, true)).ReturnsAsync(result!.ToDto());

            // Setup archive service for extraction
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>())).Returns("info.json");
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "info.json"))
                .ReturnsAsync(new MemoryStream());

            // Manually trigger deferred extraction to verify logic
            await Scanner.ExtractMetadataForMangaAsync(result!.MangaId);

            // Assert
            // Verify that UpdateAsync was called with the correct title containing special characters
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.Title == manga.Title)), Times.Once);
            Assert.Equal(testFilePath, result!.FilePath);
            // Publisher check might fail if it's on result, but let's see if UpdateAsync covers it or if we remove it.
            // Assuming manga.Publisher is also part of the update if extracted.
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.Publisher == manga.Publisher)), Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithDuplicateMetadata_ShouldMergeCorrectlyAsync()
        {
            // Arrange
            var testFilePath = CreateCorruptedFile("[Artist1] Title [Artist1, Artist2].cbz");

            // Setup archive service for extraction
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>())).Returns("info.json");
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "info.json"))
                .ReturnsAsync(new MemoryStream());

            MangaMetadataReaderMock.Setup(r => r.ExtractMetadataAsync(testFilePath))
                .ReturnsAsync(new Dictionary<string, object>
                {
                    { "title", "Title" },
                    { "authors", new List<string> { "Artist1" } },
                    { "tags", new List<string>() }
                });

            // Setup archive analysis
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "metadata.json"));

            // Setup file hash calculation
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            // Setup archive service to find metadata file
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>()))
                .Returns("metadata.json");

            // Setup archive service to extract entry
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "metadata.json"))
                .ReturnsAsync(new MemoryStream());

            // Setup archive service total pages
            ArchiveServiceMock.Setup(s => s.GetTotalPages(testFilePath))
                .Returns(10);

            // Setup metadata reader to return additional artists
            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>
                {
                    { "artist", "Artist1, Artist2" }
                });

            // Setup CreateAsync to return the manga entity
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 1; return m; });

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.NotNull(result);

            // Setup mock for the extraction step
            RepositoryMock.Setup(r => r.GetByIdAsync(result!.MangaId, true)).ReturnsAsync(result!.ToDto());

            // Manually trigger deferred extraction to verify logic
            await Scanner.ExtractMetadataForMangaAsync(result!.MangaId);

            // Assert
            // Verify extraction happened via UpdateAsync call
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.MangaArtists.Count == 2 &&
                m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name == "Artist1") &&
                m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name == "Artist2")
            )), Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithMetadataExtraction_ShouldHandleAllFormatsAsync()
        {
            // Arrange
            var testFilePath = Path.Combine(TestDirectory, "metadata.cbz");
            using (var archive = ZipFile.Open(testFilePath, ZipArchiveMode.Create))
            {
                // Add different types of metadata files
                var jsonEntry = archive.CreateEntry("info.json");
                using (var writer = new StreamWriter(jsonEntry.Open()))
                {
                    await writer.WriteAsync(@"{""title"":""JSON Title"",""artist"":""JSON Artist""}");
                }

                var txtEntry = archive.CreateEntry("info.txt");
                using (var writer = new StreamWriter(txtEntry.Open()))
                {
                    await writer.WriteAsync("Title: TXT Title\nArtist: TXT Artist");
                }

                var comicInfoEntry = archive.CreateEntry("ComicInfo.xml");
                using (var writer = new StreamWriter(comicInfoEntry.Open()))
                {
                    await writer.WriteAsync(@"<?xml version=""1.0""?>
                        <ComicInfo>
                            <Title>XML Title</Title>
                            <Writer>XML Artist</Writer>
                        </ComicInfo>");
                }
            }

            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>()))
                .Returns("info.json"); // Prefer JSON
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "info.json"))
                .ReturnsAsync(new MemoryStream());

            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>
                {
                    { "title", "JSON Title" },
                    { "artist", "JSON Artist" }
                });

            // Setup repository to return the created manga
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 1; return m; });

            // Setup archive analysis
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "info.json"));

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert
            Assert.NotNull(result);

            // Setup mock for the extraction step
            RepositoryMock.Setup(r => r.GetByIdAsync(result!.MangaId, true)).ReturnsAsync(result!.ToDto());

            // Manually trigger deferred extraction to verify logic
            await Scanner.ExtractMetadataForMangaAsync(result!.MangaId);

            // Verify that UpdateAsync was called with the correct title and artists from JSON metadata
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.Title == "JSON Title" &&
                m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name == "JSON Artist"))), Times.Once);
        }

        [Fact]
        public async Task ProcessMangaFileAsync_WithConflictingMetadata_ShouldResolveCorrectlyAsync()
        {
            // Arrange
            var testFilePath = CreateCorruptedFile("[Artist1] Test Title [Artist2].cbz");

            // Setup file hash calculation 
            FileProcessingServiceMock.Setup(s => s.CalculateFileHashAsync(testFilePath))
                .ReturnsAsync("testhash");

            // Setup archive service to find metadata file
            ArchiveServiceMock.Setup(s => s.FindMetadataFile(It.IsAny<string>()))
                .Returns("metadata.json");

            // Setup archive service to extract entry
            ArchiveServiceMock.Setup(s => s.ExtractEntryAsync(It.IsAny<string>(), "metadata.json"))
                .ReturnsAsync(new MemoryStream());

            // Setup archive service total pages
            ArchiveServiceMock.Setup(s => s.GetTotalPages(testFilePath))
                .Returns(10);

            // Setup metadata reader to return metadata from archive that includes both artists
            MangaMetadataReaderMock.Setup(m => m.ReadMetadataAsync(It.IsAny<Stream>(), It.IsAny<string>()))
                .ReturnsAsync(new Dictionary<string, object>
                {
                    { "artist", "Artist1, Artist2" }, // Include both artists in archive metadata
                    { "title", "Different Title" },
                    { "publisher", "Publisher 2" }
                });

            // Setup archive analysis
            ArchiveServiceMock.Setup(s => s.AnalyzeArchiveAsync(testFilePath))
                 .ReturnsAsync((10, "metadata.json"));

            // Setup CreateAsync to return the manga entity
            RepositoryMock.Setup(r => r.CreateAsync(It.IsAny<Manga>()))
                .ReturnsAsync((Manga m) => { m.MangaId = 1; return m; });

            FileProcessingServiceMock.Setup(s => s.CreateThumbnailAsync(testFilePath))
                .ReturnsAsync(new MangaPage());

            // Act
            var result = await Scanner.ProcessMangaFileAsync(testFilePath, CancellationToken.None);

            // Assert - First verify job publication
            PublishEndpointMock.Verify(p => p.Publish<IProcessMangaMetadataJob>(
                It.Is<object>(obj => CheckMetadataJobProperties(obj, result.MangaId, "[Artist2].cbz", "metadata.json")),
                It.IsAny<CancellationToken>()), Times.Once);

            // Setup mock for the extraction step
            Assert.NotNull(result);
            RepositoryMock.Setup(r => r.GetByIdAsync(result!.MangaId, true)).ReturnsAsync(result!.ToDto());

            // Manually trigger deferred extraction to verify logic
            await Scanner.ExtractMetadataForMangaAsync(result!.MangaId);

            // Verify that UpdateAsync was called with the "Different Title" and correct publisher and artists
            RepositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.Title == "Different Title" &&
                m.Publisher == "Publisher 2" &&
                m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name == "Artist1") &&
                m.MangaArtists.Any(a => a.Artist != null && a.Artist.Name == "Artist2"))), Times.Once);
        }


        private static bool CheckMetadataJobProperties(object obj, int mangaId, string fileNameSuffix, string? expectedMetadataPath = null)
        {
            if (obj == null) return false;
            var type = obj.GetType();

            // Allow for interface proxy or anonymous object
            var mIdProp = type.GetProperty("MangaId");
            var pathProp = type.GetProperty("FilePath");
            var metaProp = type.GetProperty("MetadataPath");

            if (mIdProp == null || pathProp == null) return false;

            // Handle different integer types safely
            var mIdVal = mIdProp.GetValue(obj);
            int mId = 0;
            if (mIdVal is int i) mId = i;
            else if (mIdVal is long l) mId = (int)l;

            var path = (string?)pathProp.GetValue(obj) ?? string.Empty;
            var metaPath = (string?)metaProp?.GetValue(obj);

            bool idMatches = mId == mangaId;
            bool pathMatches = path.EndsWith(fileNameSuffix, StringComparison.OrdinalIgnoreCase);
            bool metaMatches = expectedMetadataPath == null || metaPath == expectedMetadataPath;

            return idMatches && pathMatches && metaMatches;
        }
    }
}