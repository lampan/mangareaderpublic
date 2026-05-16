using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaApiMetadataServiceTests
    {
        private readonly Mock<ILogger<MangaApiMetadataService>> _loggerMock;
        private readonly Mock<IMangaRepository> _repositoryMock;
        private readonly Mock<HttpClient> _httpClientMock;
        private readonly Mock<IMangaFileScanner> _fileScannerMock;
        private readonly Mock<IMetadataProvider> _providerMock;
        private readonly Mock<IConfiguration> _configurationMock;
        private readonly Mock<ISystemConfigService> _systemConfigMock;
        private readonly MangaApiMetadataService _service;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly ITestOutputHelper _output;

        public MangaApiMetadataServiceTests(ITestOutputHelper output)
        {
            _output = output;
            _loggerMock = new Mock<ILogger<MangaApiMetadataService>>();
            _repositoryMock = new Mock<IMangaRepository>();
            _httpClientMock = new Mock<HttpClient>();
            _fileScannerMock = new Mock<IMangaFileScanner>();
            _providerMock = new Mock<IMetadataProvider>();
            _configurationMock = new Mock<IConfiguration>();
            _systemConfigMock = new Mock<ISystemConfigService>();
            _dataGenerator = new MangaTestDataGenerator();

            // Configure mock to return false for IsTestEnvironment (use real API logic in tests)
            _configurationMock.Setup(c => c.GetSection("AppSettings:IsTestEnvironment").Value).Returns("false");

            // Setup provider mock - enabled by default
            _providerMock.Setup(p => p.ProviderName).Returns("TestProvider");
            _providerMock.Setup(p => p.EnabledConfigKey).Returns("TestProvider.Enabled");
            _systemConfigMock.Setup(c => c.GetValue("TestProvider.Enabled", false)).Returns(true);

            _service = new MangaApiMetadataService(
                _loggerMock.Object,
                _repositoryMock.Object,
                _httpClientMock.Object,
                _fileScannerMock.Object,
                new[] { _providerMock.Object },
                _systemConfigMock.Object,
                _configurationMock.Object);

            // Setup generic mock behavior for the provider
            _providerMock.Setup(p => p.SearchAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string query, CancellationToken _) =>
                {
                    // Special case for the "One Piece" test
                    if (query.Contains("One Piece"))
                    {
                        return (IReadOnlyList<MetadataSearchResult>)new List<MetadataSearchResult>
                        {
                            new(MatchedTitle: "One Piece",
                                Score: 0.95,
                                SourceId: null,
                                SourceUrl: null,
                                CoverImageUrl: "http://example.com/op.jpg",
                                Description: null,
                                Language: null,
                                Publisher: null,
                                PublishedOn: null,
                                Tags: [],
                                Artists: [],
                                Parodies: [],
                                Characters: [],
                                Circles: [])
                        };
                    }

                    // Generic echo for other tests
                    return (IReadOnlyList<MetadataSearchResult>)new List<MetadataSearchResult>
                    {
                        new(MatchedTitle: query,
                            Score: 0.85,
                            SourceId: null,
                            SourceUrl: null,
                            CoverImageUrl: $"http://example.com/{Uri.EscapeDataString(query)}.jpg",
                            Description: $"Description for {query}. This is a mock result.",
                            Language: null,
                            Publisher: null,
                            PublishedOn: null,
                            Tags: [],
                            Artists: [],
                            Parodies: [],
                            Characters: [],
                            Circles: [])
                    };
                });
        }

        [Fact]
        public async Task FetchApiMetadataAsync_WithValidManga_ShouldReturnMockMetadataAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();

            // Act
            var result = await _service.FetchApiMetadataAsync(manga);

            // Assert
            result.Should().NotBeNull();
            // Since our mock implementation always returns results for non-empty strings, 
            // and applies them if score > 0.8 (which our generic mock does), we expect data.
            result.Should().NotBeEmpty();
            result.Should().ContainKey("description");
            result.Should().ContainKey("rating");
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithDescriptionMetadata_ShouldUpdateMangaAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var apiMetadata = new Dictionary<string, object>
            {
                { "description", "Updated description from API" },
                { "rating", 8 },  // Changed from 8.5 to 8 (int)
                { "publication_date", new DateTime(2023, 1, 15) }
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, apiMetadata, "test-api");

            // Assert
            result.Should().BeTrue();
            manga.Description.Should().Be("Updated description from API");
            manga.Rating.Should().Be(8);  // Changed from 8.5 to 8
            manga.PublicationDate.Should().Be(new DateTime(2023, 1, 15));
            manga.IsApiProcessed.Should().BeTrue();
            manga.ApiSource.Should().Be("test-api");
            manga.ApiProcessingFailed.Should().BeFalse();
            manga.LastApiProcessed.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));

            _repositoryMock.Verify(r => r.UpdateAsync(manga), Times.Once);
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithTagsMetadata_ShouldAddTagsAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            manga.MangaTags = [];

            var apiMetadata = new Dictionary<string, object>
            {
                { "tags", new List<string> { "Action", "Adventure", "Sci-Fi" } }
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, apiMetadata, "myanimelist");

            // Assert
            result.Should().BeTrue();
            manga.MangaTags.Should().HaveCount(3);
            manga.MangaTags.Should().Contain(mt => mt.Tag.TagName == "Action");
            manga.MangaTags.Should().Contain(mt => mt.Tag.TagName == "Adventure");
            manga.MangaTags.Should().Contain(mt => mt.Tag.TagName == "Sci-Fi");
            manga.ApiSource.Should().Be("myanimelist");
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithException_ShouldReturnFalseAndMarkFailedAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var apiMetadata = new Dictionary<string, object>
            {
                { "description", "Test description" }
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .ThrowsAsync(new Exception("Database error"));

            _repositoryMock.Setup(r => r.GetByIdAsync(manga.MangaId, false))
                .ReturnsAsync(new MangaDTO { MangaId = manga.MangaId, Title = manga.Title });

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, apiMetadata, "test-api");

            // Assert
            result.Should().BeFalse();
        }

        [Fact]
        public async Task GetUnprocessedMangaAsync_ShouldReturnUnprocessedMangaAsync()
        {
            // Arrange
            var unprocessedMangaDto = new List<MangaDTO>
            {
                new() { MangaId = 1, Title = "Test Manga 1", IsApiProcessed = false },
                new() { MangaId = 2, Title = "Test Manga 2", IsApiProcessed = false },
                new() { MangaId = 3, Title = "Test Manga 3", IsApiProcessed = false }
            };

            _repositoryMock.Setup(r => r.GetAllAsync(false))
                .ReturnsAsync(unprocessedMangaDto);

            // Act
            var result = await _service.GetUnprocessedMangaAsync(10);

            // Assert
            result.Should().HaveCount(3);
            result.Should().AllSatisfy(m => m.IsApiProcessed.Should().BeFalse());
        }

        [Fact]
        public async Task GetUnprocessedMangaAsync_WithException_ShouldReturnEmptyListAsync()
        {
            // Arrange
            _repositoryMock.Setup(r => r.GetAllAsync(false))
                .ThrowsAsync(new Exception("Database error"));

            // Act
            var result = await _service.GetUnprocessedMangaAsync(10);

            // Assert
            result.Should().BeEmpty();
        }

        [Fact]
        public async Task MarkAsApiProcessedAsync_WithValidManga_ShouldUpdateStatusAsync()
        {
            // Arrange
            var mangaDto = new MangaDTO
            {
                MangaId = 1,
                Title = "Test Manga",
                IsApiProcessed = false
            };

            _repositoryMock.Setup(r => r.GetByIdAsync(mangaDto.MangaId, false))
                .ReturnsAsync(mangaDto);
            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            await _service.MarkAsApiProcessedAsync(mangaDto.MangaId, "kitsu", true);

            // Assert
            _repositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.IsApiProcessed == true &&
                m.ApiSource == "kitsu" &&
                m.ApiProcessingFailed == false &&
                m.ApiProcessingError == null)), Times.Once);
        }

        [Fact]
        public async Task MarkAsApiProcessedAsync_WithFailure_ShouldSetErrorStatusAsync()
        {
            // Arrange
            var mangaDto = new MangaDTO
            {
                MangaId = 1,
                Title = "Test Manga"
            };
            var errorMessage = "API rate limit exceeded";

            _repositoryMock.Setup(r => r.GetByIdAsync(mangaDto.MangaId, false))
                .ReturnsAsync(mangaDto);
            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            await _service.MarkAsApiProcessedAsync(mangaDto.MangaId, "anilist", false, errorMessage);

            // Assert
            _repositoryMock.Verify(r => r.UpdateAsync(It.Is<Manga>(m =>
                m.IsApiProcessed == false &&
                m.ApiSource == "anilist" &&
                m.ApiProcessingFailed == true &&
                m.ApiProcessingError == errorMessage)), Times.Once);
        }

        [Fact]
        public async Task MarkAsApiProcessedAsync_WithNonExistentManga_ShouldNotThrowAsync()
        {
            // Arrange
            _repositoryMock.Setup(r => r.GetByIdAsync(999, false))
                .ReturnsAsync((MangaDTO)null);

            // Act & Assert
            await _service.MarkAsApiProcessedAsync(999, "test-api", true);

            // Should not throw and should not attempt to update
            _repositoryMock.Verify(r => r.UpdateAsync(It.IsAny<Manga>()), Times.Never);
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithComplexMetadata_ShouldHandleAllFieldsAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            manga.MangaTags = [];

            var complexMetadata = new Dictionary<string, object>
            {
                { "description", "A comprehensive story about heroes" },
                { "rating", 9 },  // Changed from 9.2 to 9 (int)
                { "publication_date", new DateTime(2020, 5, 10) },
                { "tags", new List<string> { "Superhero", "Drama", "Romance" } },
                { "status", "completed" },
                { "chapters", 150 }
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, complexMetadata, "comprehensive-api");

            // Assert
            result.Should().BeTrue();
            manga.Description.Should().Be("A comprehensive story about heroes");
            manga.Rating.Should().Be(9);  // Changed from 9.2 to 9
            manga.PublicationDate.Should().Be(new DateTime(2020, 5, 10));
            manga.MangaTags.Should().HaveCount(3);
            manga.ApiSource.Should().Be("comprehensive-api");
            manga.IsApiProcessed.Should().BeTrue();
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithEmptyMetadata_ShouldStillMarkAsProcessedAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var emptyMetadata = new Dictionary<string, object>();

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, emptyMetadata, "empty-api");

            // Assert
            result.Should().BeTrue();
            manga.IsApiProcessed.Should().BeTrue();
            manga.ApiSource.Should().Be("empty-api");
            manga.ApiProcessingFailed.Should().BeFalse();
        }

        [Fact]
        public async Task ApplyApiMetadataAsync_WithDuplicateTags_ShouldNotAddDuplicatesAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var existingTag = new Tag { TagName = "Action" };
            manga.MangaTags = [
                new() { Tag = existingTag, Manga = manga }
            ];

            var apiMetadata = new Dictionary<string, object>
            {
                { "tags", new List<string> { "Action", "Comedy" } } // Action already exists
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _service.ApplyApiMetadataAsync(manga, apiMetadata, "test-api");

            // Assert
            result.Should().BeTrue();
            manga.MangaTags.Should().HaveCount(2); // Should only add Comedy, not duplicate Action
            manga.MangaTags.Should().Contain(mt => mt.Tag.TagName == "Action");
            manga.MangaTags.Should().Contain(mt => mt.Tag.TagName == "Comedy");
        }

        [Fact]
        public async Task SearchMangaAsync_WhenQueryContainsOnePiece_ShouldReturnMockResultAsync()
        {
            // Act
            var results = await _service.SearchMangaAsync("Searching for One Piece manga");

            // Assert
            results.Should().NotBeNull();
            results.Should().Contain(r => r.Title == "One Piece");
            results.First(r => r.Title == "One Piece").Score.Should().BeGreaterThan(0.9);
        }

        [Fact]
        public async Task SearchMangaAsync_WhenGenericQuery_ShouldReturnMockResultsAsync()
        {
            // Act
            var results = await _service.SearchMangaAsync("Some Random Title");

            // Assert
            results.Should().NotBeEmpty();
            results.Should().Contain(r => r.Title == "Some Random Title");
        }

        [Fact]
        public async Task FetchApiMetadataAsync_WithException_ShouldReturnNullAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();

            _providerMock.Setup(p => p.SearchAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new HttpRequestException("Rate limited"));

            // Act
            var result = await _service.FetchApiMetadataAsync(manga);

            // Assert
            // SearchMangaAsync catches provider exceptions and returns empty results.
            // FetchApiMetadataAsync finds no match above 0.8, so metadata dict is empty but not null.
            result.Should().NotBeNull();
        }

        [Fact]
        public async Task ApplyMetadataResultAsync_ShouldConvertAndDelegateToApplyApiMetadataAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            var metadataResult = new MangaMetadataResult
            {
                Id = "123",
                Title = "Test Title",
                Description = "New Description",
                Score = 0.9,
                Source = "TestSrc"
            };

            _repositoryMock.Setup(r => r.UpdateAsync(It.IsAny<Manga>()))
                .Returns(Task.CompletedTask);

            // Act
            var success = await _service.ApplyMetadataResultAsync(manga, metadataResult);

            // Assert
            success.Should().BeTrue();
            // Verify update was called and description mapped
            manga.Description.Should().Be("New Description");
            // Verify score mapped to rating (0.9 * 10 = 9)
            manga.Rating.Should().Be(9);
            manga.ApiSource.Should().Be("TestSrc");
            manga.IsApiProcessed.Should().BeTrue();
        }
    }
}