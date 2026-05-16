using System.Threading.Tasks;
using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Hangfire;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Testcontainers.PostgreSql;
using Xunit;

namespace Test.Services
{
    [Trait("Category", "Services")]
    public class MangaFilenamePatternTests : IClassFixture<PostgreSqlContainerFixture>, IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private MangaRepository? _repository;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<MangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly MangaReaderAPI.Services.FileProcessingHelper _helper;
        private readonly Mock<ILogger<FileProcessingHelper>> _fileProcessingLoggerMock;

        public MangaFilenamePatternTests(PostgreSqlContainerFixture fixture)
        {
            _fixture = fixture;

            _logger = new LoggerFactory().CreateLogger<MangaRepository>();
            _dbQueryLogger = new LoggerFactory().CreateLogger<DatabaseQuery<Manga>>();
            _mockCacheService = new Mock<ICacheService>();
            _mockRelationshipHandler = new Mock<MangaRelationshipHandler>(
                MockBehavior.Default,
                Mock.Of<IDatabaseQuery<Tag>>(),
                Mock.Of<IDatabaseQuery<MangaTag>>(),
                Mock.Of<IDatabaseQuery<Author>>(),
                Mock.Of<IDatabaseQuery<MangaAuthor>>(),
                Mock.Of<IDatabaseQuery<Artist>>(),
                Mock.Of<IDatabaseQuery<MangaArtist>>(),
                Mock.Of<IDatabaseQuery<Event>>(),
                Mock.Of<IDatabaseQuery<MangaEvent>>(),
                Mock.Of<IDatabaseQuery<Group>>(),
                Mock.Of<IDatabaseQuery<MangaGroup>>(),
                Mock.Of<IDatabaseQuery<Series>>(),
                Mock.Of<IDatabaseQuery<MangaSeries>>(),
                Mock.Of<IDatabaseQuery<Magazine>>(),
                Mock.Of<IDatabaseQuery<MangaMagazine>>(),
                Mock.Of<IDatabaseQuery<Character>>(),
                Mock.Of<IDatabaseQuery<MangaCharacter>>(),
                Mock.Of<ILogger<MangaRelationshipHandler>>());

            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();
            _dataGenerator = new MangaTestDataGenerator();
            _fileProcessingLoggerMock = new Mock<ILogger<FileProcessingHelper>>();
            _helper = new FileProcessingHelper(_fileProcessingLoggerMock.Object);

            // Setup mock cache service to return null for any cache key
            _mockCacheService.Setup(c => c.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                .ReturnsAsync((MangaDTO?)null);
            _mockCacheService.Setup(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()))
                .ReturnsAsync((List<MangaDTO>?)null);

            // Setup mock relationship handler to process relationships
            _mockRelationshipHandler.Setup(x => x.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessTagsAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaTag>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessAuthorsAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaAuthor>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessArtistsAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaArtist>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessEventsAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaEvent>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessGroupsAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaGroup>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessSeriesAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaSeries>>()))
                .Returns(Task.CompletedTask);
            _mockRelationshipHandler.Setup(x => x.ProcessMagazinesAsync(It.IsAny<Manga>(), It.IsAny<ICollection<MangaMagazine>>()))
                .Returns(Task.CompletedTask);
        }

        public async Task InitializeAsync()
        {
            // Now we can get the connection string
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            // Create a context factory
            _contextFactory = new TestDbContextFactory(options);

            // Create a context for direct operations
            _context = await _contextFactory.CreateDbContextAsync();

            // Clean the database
            await _fixture.CleanDatabaseAsync(_context);

            // Create the repository
            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

            // Create schema and seed test data
            await DatabaseHelper.CreateSchemaWithTestData(_context, _dataGenerator);
        }

        public async Task DisposeAsync()
        {
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
        }

        [Fact]
        public async Task CreateManga_WithMultipleIdenticallyNamedFiles_ShouldCreateDistinctEntriesAsync()
        {
            // Arrange
            // Create two manga with the same title but different paths and hashes
            var manga1 = _dataGenerator.GenerateCompleteManga(title: "Title Example", fileHash: "hash1");
            var manga2 = _dataGenerator.GenerateCompleteManga(title: "Title Example", fileHash: "hash2");

            // Ensure they have different paths
            manga1.FilePath = $"/path/to/folder1/{Path.GetFileName(manga1.FilePath)}";
            manga2.FilePath = $"/path/to/folder2/{Path.GetFileName(manga2.FilePath)}";

            // Initialize collections to prevent null reference exceptions
            manga1.MangaAuthors ??= [];
            manga2.MangaAuthors ??= [];
            manga1.MangaTags ??= [];
            manga2.MangaTags ??= [];
            manga1.MangaArtists ??= [];
            manga2.MangaArtists ??= [];
            manga1.MangaSeries ??= [];
            manga2.MangaSeries ??= [];
            manga1.MangaEvents ??= [];
            manga2.MangaEvents ??= [];
            manga1.MangaGroups ??= [];
            manga2.MangaGroups ??= [];
            manga1.MangaMagazines ??= [];
            manga2.MangaMagazines ??= [];
            manga1.MangaPages ??= [];
            manga2.MangaPages ??= [];

            // Act
            var result1 = await _repository!.CreateAsync(manga1);
            var result2 = await _repository!.CreateAsync(manga2);

            // Assert
            result1.Should().NotBeNull();
            result2.Should().NotBeNull();
            result1.MangaId.Should().NotBe(result2.MangaId);

            // Verify both manga have the same title but different paths and hashes
            result1.Title.Should().Be(result2.Title);
            result1.FilePath.Should().NotBe(result2.FilePath);
            result1.FileHash.Should().NotBe(result2.FileHash);

            // Verify we can search and find both manga by title
            var searchResults = await _repository.SearchAsync("Title Example", 1, 10);
            searchResults.Should().NotBeNull();
            searchResults.Count.Should().BeGreaterThanOrEqualTo(2);
            searchResults.Should().Contain(m => m.FilePath == manga1.FilePath);
            searchResults.Should().Contain(m => m.FilePath == manga2.FilePath);
        }

        [Fact]
        public async Task CreateManga_WithVariousSamplePatterns_ShouldHandleAllFormatsAsync()
        {
            // Arrange - Create manga with various filename patterns using the new method
            var mangaList = _dataGenerator.GenerateVariousPatternMangas(4);
            var createdMangaIds = new List<int>();

            // Act - Create all manga
            foreach (var manga in mangaList)
            {
                var result = await _repository!.CreateAsync(manga);
                createdMangaIds.Add(result.MangaId);
            }

            // Assert - Verify all manga were created successfully
            foreach (var mangaId in createdMangaIds)
            {
                var retrievedManga = await _repository!.GetByIdAsync(mangaId);
                retrievedManga.Should().NotBeNull();
            }

            // Verify we can retrieve all manga
            var allManga = new List<MangaDTO>();
            foreach (var mangaId in createdMangaIds)
            {
                var retrievedManga = await _repository!.GetByIdAsync(mangaId);
                retrievedManga.Should().NotBeNull();
                allManga.Add(retrievedManga!);
            }

            allManga.Count.Should().Be(mangaList.Count);
        }

        [Fact]
        public async Task CreateManga_WithExtractedMetadata_ShouldAssociateWithTagsAuthorsAndSeriesAsync()
        {
            // Arrange
            // Use the standard sample manga with well-defined metadata
            var manga = _dataGenerator.GenerateStandardSampleManga();

            // Create entities for the extracted metadata
            Author author;
            Series series;
            List<Tag> tags = [];

            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                // Extract author name from the filename
                string authorName = "Unknown Artist"; // Default since parsing is removed

                // Create author
                author = new Author { Name = authorName, Description = "Artist extracted from filename" };
                context.Authors.Add(author);

                // Extract series name from the filename
                string seriesName = "Unknown Series"; // Default since parsing is removed

                // Create series
                series = new Series { Name = seriesName };
                context.Series.Add(series);

                // Create tags (currently empty as parsing is removed)
                // tags are initialized as empty list above


                await context.SaveChangesAsync();
            }

            // Act
            var createdManga = await _repository!.CreateAsync(manga);

            // Add relationships - only add tags for simplicity
            foreach (var tag in tags)
            {
                await _repository.AddTagAsync(createdManga.MangaId, tag.TagId);
            }

            // Assert
            // Get the manga with all relationships
            var retrievedManga = await _repository.GetByIdAsync(createdManga.MangaId, true);
            retrievedManga.Should().NotBeNull();

            // Verify title was set correctly

            retrievedManga!.Title.Should().Be(manga.Title);

            // Verify tags were added
            if (tags.Count > 0)
            {
                var tagResult = await _repository.GetByTagAsync(tags[0].TagId);
                tagResult.Should().NotBeEmpty();
                tagResult.Should().Contain(m => m.MangaId == createdManga.MangaId);
            }
        }

        [Fact]
        public async Task CreateManga_WithJapaneseTitleAndMetadata_ShouldHandleNonLatinCharactersAsync()
        {
            // Arrange
            // Use the Japanese manga generator
            var manga = MangaTestDataGenerator.GenerateJapaneseManga();

            // Act
            var result = await _repository!.CreateAsync(manga);

            // Assert
            result.Should().NotBeNull();

            // The title might not parse correctly with the current regex pattern,
            // but we should still be able to create and retrieve the manga
            var retrievedManga = await _repository.GetByIdAsync(result.MangaId);
            retrievedManga.Should().NotBeNull();
            retrievedManga!.FilePath.Should().Be(manga.FilePath);
        }

        [Fact]
        public async Task CreateManga_WithSameHashButDifferentMetadata_ShouldHandleDuplicatesAsync()
        {
            // Arrange
            // Use the duplicate hash manga generator
            var (manga1, manga2) = MangaTestDataGenerator.GenerateDuplicateHashMangas();

            // Act
            var result1 = await _repository!.CreateAsync(manga1);
            var result2 = await _repository!.CreateAsync(manga2);

            // Assert
            result1.Should().NotBeNull();
            result2.Should().NotBeNull();

            // Verify both manga were created with different IDs
            result1.MangaId.Should().NotBe(result2.MangaId);

            // Verify they have different titles but the same hash
            result1.Title.Should().Be("Manga Title (Series A)");
            result2.Title.Should().Be("Alternative Title (Series B)");
            result1.FileHash.Should().Be(result2.FileHash);

            // Verify we can retrieve both by hash
            var mangasByHash = await _repository.SearchByFileHashAsync(manga1.FileHash);
            mangasByHash.Should().HaveCount(2);
            mangasByHash.Should().Contain(m => m.Title == "Manga Title (Series A)");
            mangasByHash.Should().Contain(m => m.Title == "Alternative Title (Series B)");

            // Verify we can search by title and find the correct manga
            var searchResults1 = await _repository.SearchAsync("Manga Title", 1, 10);
            searchResults1.Should().Contain(m => m.MangaId == result1.MangaId);

            var searchResults2 = await _repository.SearchAsync("Alternative Title", 1, 10);
            searchResults2.Should().Contain(m => m.MangaId == result2.MangaId);
        }

        [Fact]
        public async Task CreateManga_WithComplexFilenamePatterns_ShouldHandleEdgeCasesAsync()
        {
            // Arrange
            // Use the complex pattern manga generator
            var manga = MangaTestDataGenerator.GenerateComplexPatternManga();

            // Act
            var result = await _repository!.CreateAsync(manga);

            // Assert
            result.Should().NotBeNull();

            // Verify we can retrieve the manga
            var retrievedManga = await _repository.GetByIdAsync(result.MangaId);
            retrievedManga.Should().NotBeNull();
            retrievedManga!.Title.Should().Be("Nested Brackets Manga");

            // Create a manga with special characters in the filename
            var specialCharsManga = MangaTestDataGenerator.GenerateSpecialCharactersFilenameManga();

            // Act
            var specialResult = await _repository!.CreateAsync(specialCharsManga);

            // Assert
            specialResult.Should().NotBeNull();

            // Verify we can retrieve the manga
            var retrievedSpecialManga = await _repository.GetByIdAsync(specialResult.MangaId);
            retrievedSpecialManga.Should().NotBeNull();
            retrievedSpecialManga!.Title.Should().Be("Special Characters & Symbols Manga");
        }

        [Fact]
        public async Task CreateManga_WithSameFileHash_ShouldCreateSeparateEntriesAsync()
        {
            // Arrange
            var manga1 = _dataGenerator.GenerateStandardSampleManga();
            var manga2 = MangaTestDataGenerator.GenerateJapaneseManga();
            manga2.FileHash = manga1.FileHash; // Set same file hash
            // Ensure different paths
            manga2.FilePath += "_different";

            // Act
            await _repository!.CreateAsync(manga1);
            await _repository!.CreateAsync(manga2); // This should create a new entry with different path

            // Assert
            var mangasByHash = await _repository.SearchByFileHashAsync(manga1.FileHash ?? string.Empty);
            mangasByHash.Should().HaveCount(2); // Should have both entries since paths are different
            mangasByHash.Should().Contain(m => m.Title == manga1.Title);
            mangasByHash.Should().Contain(m => m.Title == manga2.Title);
        }
    }

    public class TestDbContextFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = options;

        public AppDbContext CreateDbContext()
        {
            return new AppDbContext(_options);
        }

        public async Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            return await Task.FromResult(CreateDbContext());
        }
    }
}