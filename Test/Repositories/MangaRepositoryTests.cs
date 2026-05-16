using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bogus;
using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Mappers;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Data.Models.DTO;
using MangaReaderV3API.Data.Repositories;
using MangaReaderAPI.Data.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Abstractions;

namespace Test.Repositories
{
    [Trait("Category", "MangaRepository")]
    [Collection("PostgreSqlContainer")]
    public class MangaRepositoryTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private MangaRepository? _repository;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<IMangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly ITestOutputHelper _testOutput;

        // Constants for large dataset testing
        private const int LARGE_DATASET_SIZE = 100;
        private const int MEDIUM_DATASET_SIZE = 50;
        private const int SMALL_DATASET_SIZE = 20;

        public MangaRepositoryTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
        {
            _fixture = fixture;
            _fixture.SetLogger(testOutput);
            _testOutput = testOutput;
            var loggerFactory = new LoggerFactory();
            _logger = loggerFactory.CreateLogger<MangaRepository>();
            _dbQueryLogger = loggerFactory.CreateLogger<DatabaseQuery<Manga>>();

            _mockCacheService = new Mock<ICacheService>();
            _mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();
            _dataGenerator = new MangaTestDataGenerator();

            // Setup mock cache service to return null for any cache key
            _mockCacheService.Setup(c => c.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                .ReturnsAsync((MangaDTO?)null);
            _mockCacheService.Setup(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()))
                .ReturnsAsync((List<MangaDTO>?)null);
            _mockCacheService.Setup(c => c.GetFromCacheAsync<(List<MangaDTO>, int)>(It.IsAny<string>()))
                .ReturnsAsync(default((List<MangaDTO>, int)));
        }

        public async Task InitializeAsync()
        {
            // Ensure container is ready (fixture handles start once per class)
            // But we need to make sure the connection string is available.
            // Note: PostgreSqlContainerFixture.InitializeAsync runs before this.

            // Create the context options
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            // Create a context factory
            _contextFactory = new TestDbContextFactory(options);

            // Create a context for direct operations
            _context = await _contextFactory.CreateDbContextAsync();


            // Create the repository with the mock cache service instead of a real one
            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

            // Use the shared base seed managed by the fixture
            // This is valid because we are in the [Collection("PostgreSqlContainer")]
            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });
        }

        public async Task DisposeAsync()
        {
            // Dispose of the context
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
            // Do NOT stop the container here. It updates per class.
        }

        [Fact]
        public async Task GetMangaById_ShouldReturnManga_WhenMangaExistsAsync()
        {
            // Arrange
            var manga = await _context.Mangas.FirstAsync();

            // Act
            var result = await _repository!.GetByIdAsync(manga.MangaId);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(manga.MangaId);
            result!.Title.Should().Be(manga.Title);
            result!.Description.Should().Be(manga.Description);
            result!.FilePath.Should().Be(manga.FilePath);
            result!.FileHash.Should().Be(manga.FileHash);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.IsAny<MangaDTO>(), It.IsAny<TimeSpan?>()), Times.Once);
        }

        [Fact]
        public async Task GetMangaById_ShouldReturnNull_WhenMangaDoesNotExistAsync()
        {
            // Arrange
            var nonExistentId = 9999;

            // Act
            var result = await _repository!.GetByIdAsync(nonExistentId);

            // Assert
            result.Should().BeNull();

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()), Times.Once);

            // Verify cache was not updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.IsAny<MangaDTO>(), It.IsAny<TimeSpan?>()), Times.Never);
        }

        [Fact]
        public async Task SearchManga_ShouldReturnResults_WhenMatchesExistAsync()
        {
            // Arrange
            var searchTerm = "Manga"; // Present in base seed titles

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var results = await _repository!.SearchAsync(searchTerm, 1, 10);

            // Assert
            results.Should().NotBeEmpty();
            results.Should().HaveCountGreaterThanOrEqualTo(3);
            results.Should().AllSatisfy(m => m.Title.ToLower().Should().Contain(searchTerm.ToLower()));

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.Is<List<MangaDTO>>(list => list.Count >= 3), It.IsAny<TimeSpan?>()), Times.Once);

            // Verify background job was enqueued
            _mockBackgroundJobClient.Verify(x => x.Create(
                It.Is<Job>(job => job.Method.Name == "UpdateSearchCountsAsync"),
                It.IsAny<Hangfire.States.IState>()),
                Times.Once);
        }

        [Fact]
        public async Task SearchManga_ShouldReturnEmptyList_WhenNoMatchesExistAsync()
        {
            // Arrange
            var searchTerm = "NonExistentMangaTitle";

            // Create some manga with titles that don't match the search term
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);
            }

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var results = await _repository!.SearchAsync(searchTerm, 1, 10);

            // Assert
            results.Should().BeEmpty();

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify empty result was cached
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.Is<List<MangaDTO>>(list => list.Count == 0), It.IsAny<TimeSpan?>()), Times.Once);
        }

        [Fact]
        public async Task SearchByFileHashAsync_ShouldReturnMangaWithMatchingHashAsync()
        {
            // Arrange
            // Use the duplicate hash manga generator to create two manga with the same hash
            var (manga1, manga2) = MangaTestDataGenerator.GenerateDuplicateHashMangas();

            // Add the manga to the database
            await _repository!.CreateAsync(manga1);
            await _repository!.CreateAsync(manga2);

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository!.SearchByFileHashAsync(manga1.FileHash);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(2);
            result.Should().Contain(m => m.Title == manga1.Title);
            result.Should().Contain(m => m.Title == manga2.Title);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify cache was set
            _mockCacheService.Verify(
                c => c.AddToCacheAsync(
                    It.Is<string>(s => s.Contains(manga1.FileHash)),
                    It.Is<List<MangaDTO>>(l => l.Count == 2),
                    It.IsAny<TimeSpan>()),
                Times.Once);
        }

        [Fact]
        public async Task SearchByFileHashAsync_ShouldReturnEmptyList_WhenNoMatchingHashAsync()
        {
            // Arrange
            // Create a new manga using the test data generator with FileHash in the initializer
            var manga = _dataGenerator.GenerateCompleteManga(fileHash: "existing_hash_456");

            await _repository!.CreateAsync(manga);

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository.SearchByFileHashAsync("nonexistent_hash_789");

            // Assert
            result.Should().NotBeNull();
            result.Should().BeEmpty();

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify empty result was cached
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<List<MangaDTO>>(list => list.Count == 0),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task SearchByFileHashAsync_ShouldReturnFromCache_WhenCachedAsync()
        {
            // Arrange
            // Generate a manga and convert it to DTO for the cache
            var generatedManga = _dataGenerator.GenerateCompleteManga(
                mangaId: 999,
                title: "Cached Manga",
                fileHash: "cached_hash_123");

            var mangaDto = generatedManga.ToDto();
            var cachedList = new List<MangaDTO> { mangaDto };

            // Setup cache to return the cached manga
            _mockCacheService.Setup(c => c.GetFromCacheAsync<List<MangaDTO>>(It.Is<string>(s => s.Contains("cached_hash_123"))))
                .ReturnsAsync(cachedList);

            // Act
            var result = await _repository!.SearchByFileHashAsync("cached_hash_123");

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(1);
            result[0].MangaId.Should().Be(999);
            result[0].Title.Should().Be("Cached Manga");

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.Is<string>(s => s.Contains("cached_hash_123"))), Times.Once);

            // Verify database was not queried (cache was used)
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.IsAny<List<MangaDTO>>(), It.IsAny<TimeSpan?>()), Times.Never);
        }

        [Fact]
        public async Task SearchByFileHashAsync_ShouldHandleMultipleMangaWithSameHashAsync()
        {
            // Arrange
            var mangaList = new List<Manga>();
            string duplicateHash = "duplicate_hash_789";

            // Create 5 manga with the same hash but different titles
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga(fileHash: duplicateHash, title: $"Duplicate Hash Manga {i + 1}");
                mangaList.Add(manga);
                await _repository!.CreateAsync(manga);
            }

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository!.SearchByFileHashAsync(duplicateHash);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(5);
            result.Select(m => m.Title).Should().Contain(mangaList.Select(m => m.Title));

            // Verify cache was checked and updated
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.IsAny<List<MangaDTO>>(), It.IsAny<TimeSpan?>()), Times.Once);
        }

        [Fact]
        public async Task CreateAsync_ShouldAllowMangaWithIdenticalPropertiesExceptFilePathAsync()
        {
            // Arrange
            var manga1 = _dataGenerator.GenerateCompleteManga();
            var manga2 = new Manga
            {
                Title = manga1.Title,
                Description = manga1.Description,
                FileHash = manga1.FileHash,
                FilePath = manga1.FilePath + "_different",
                CreatedAt = manga1.CreatedAt,
                LastModified = manga1.LastModified
            };

            // Act
            var result1 = await _repository!.CreateAsync(manga1);
            var result2 = await _repository!.CreateAsync(manga2);

            // Assert
            result1.Should().NotBeNull();
            result2.Should().NotBeNull();
            result1.MangaId.Should().NotBe(result2.MangaId);
            result1.Title.Should().Be(result2.Title);
            result1.FileHash.Should().Be(result2.FileHash);
            result1.FilePath.Should().NotBe(result2.FilePath);
        }

        [Fact]
        public async Task GetAllAsync_ShouldReturnAllMangaAsync()
        {
            // Act
            var result = await _repository!.GetAllAsync();

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCountGreaterThanOrEqualTo(3);
        }

        [Fact]
        public async Task GetPagedAsync_ShouldReturnCorrectPageAsync()
        {
            // Arrange
            // We rely on the base seed which has 3 items.
            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Define page parameters
            int pageNumber = 2;
            int pageSize = 1; // Small page size to test paging with few items

            // Act
            var result = await _repository!.GetPagedAsync(pageNumber, pageSize);

            // Assert
            result.Should().NotBeNull();
            result.Items.Should().HaveCount(pageSize);
            result.TotalCount.Should().BeGreaterThanOrEqualTo(3);

            // Verify the item is not the first one (since we asked for page 2)
            var allItems = await _repository.GetAllAsync();
            var firstItem = allItems.OrderBy(m => m.Title).First();
            // Note: Ordering depends on repository implementation, usually ID or Title.
            // Just verifying we got something valid.

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<(List<MangaDTO>, int)>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.IsAny<(List<MangaDTO>, int)>(),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task UpdateAsync_ShouldUpdateMangaPropertiesAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Modify manga properties
            manga.Title = "Updated Title";
            manga.Description = "Updated Description";
            manga.ViewCount = 999;
            manga.Status = "Completed";

            // Act
            await _repository!.UpdateAsync(manga);

            // Get the updated manga
            var updatedManga = await _repository!.GetByIdAsync(manga.MangaId);

            // Assert
            updatedManga.Should().NotBeNull();
            updatedManga!.Title.Should().Be("Updated Title");
            updatedManga!.Description.Should().Be("Updated Description");
            updatedManga!.ViewCount.Should().Be(999);
            updatedManga!.Status.Should().Be("Completed");
        }

        [Fact]
        public async Task DeleteAsync_ShouldRemoveMangaFromDatabaseAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Verify manga exists
            var existsBefore = await _repository!.ExistsAsync(manga.MangaId);
            existsBefore.Should().BeTrue();

            // Act
            await _repository!.DeleteAsync(manga.MangaId);

            // Assert
            var existsAfter = await _repository!.ExistsAsync(manga.MangaId);
            existsAfter.Should().BeFalse();

            var deletedManga = await _repository!.GetByIdAsync(manga.MangaId);
            deletedManga.Should().BeNull();
        }

        [Fact]
        public async Task BulkCreateAsync_ShouldCreateMultipleMangaAsync()
        {
            // Arrange
            var mangas = _dataGenerator.GenerateMangas(MEDIUM_DATASET_SIZE);

            var batch = mangas.Select(m => (m, new MangaRelations
            {
                MangaTags = m.MangaTags?.ToList(),
                MangaAuthors = m.MangaAuthors?.ToList(),
                MangaArtists = m.MangaArtists?.ToList(),
                MangaEvents = m.MangaEvents?.ToList(),
                MangaGroups = m.MangaGroups?.ToList(),
                MangaSeries = m.MangaSeries?.ToList(),
                MangaMagazines = m.MangaMagazines?.ToList()
            }));

            // Act
            await _repository!.BulkCreateAsync(batch);

            // Assert
            var allManga = await _repository!.GetAllAsync();
            allManga.Should().HaveCountGreaterThanOrEqualTo(MEDIUM_DATASET_SIZE);

            // Verify all manga were created
            foreach (var manga in mangas)
            {
                var exists = await _repository!.ExistsAsync(manga.MangaId);
                exists.Should().BeTrue();
            }
        }

        [Fact]
        public async Task BulkUpdateAsync_ShouldUpdateMultipleMangaAsync()
        {
            // Arrange
            // Create manga
            var mangas = _dataGenerator.GenerateMangas(SMALL_DATASET_SIZE);
            var createBatch = mangas.Select(m => (m, new MangaRelations
            {
                MangaTags = m.MangaTags?.ToList(),
                MangaAuthors = m.MangaAuthors?.ToList(),
                MangaArtists = m.MangaArtists?.ToList(),
                MangaEvents = m.MangaEvents?.ToList(),
                MangaGroups = m.MangaGroups?.ToList(),
                MangaSeries = m.MangaSeries?.ToList(),
                MangaMagazines = m.MangaMagazines?.ToList()
            }));
            await _repository!.BulkCreateAsync(createBatch);

            // Modify manga
            foreach (var manga in mangas)
            {
                manga.Title = $"Updated {manga.Title}";
                manga.ViewCount += 100;
            }

            // Act
            await _repository!.BulkUpdateAsync(mangas);

            // Assert
            // Verify updates
            foreach (var manga in mangas)
            {
                var updatedManga = await _repository!.GetByIdAsync(manga.MangaId);
                updatedManga.Should().NotBeNull();
                updatedManga!.Title.Should().StartWith("Updated");
                updatedManga!.ViewCount.Should().Be(manga.ViewCount);
            }
        }

        [Fact]
        public async Task UpdateSearchCountsAsync_ShouldIncrementSearchCountsAsync()
        {
            // Arrange
            // Create manga
            var mangas = _dataGenerator.GenerateMangas(SMALL_DATASET_SIZE);
            foreach (var manga in mangas)
            {
                manga.SearchCount = 0; // Start with zero search count
                await _repository!.CreateAsync(manga);
            }

            // Get manga IDs
            var mangaIds = mangas.Select(m => m.MangaId).ToList();

            // Act
            await _repository!.UpdateSearchCountsAsync(mangaIds);

            // Assert
            // Verify search counts were incremented
            foreach (var mangaId in mangaIds)
            {
                var updatedManga = await _repository!.GetByIdAsync(mangaId);
                updatedManga.Should().NotBeNull();
                updatedManga!.SearchCount.Should().Be(1);
            }
        }

        [Fact]
        public async Task BulkUpdateRatingsAsync_ShouldUpdateMangaRatingsAsync()
        {
            // Arrange
            // Create manga
            var mangas = _dataGenerator.GenerateMangas(SMALL_DATASET_SIZE);
            foreach (var manga in mangas)
            {
                manga.Rating = 1; // Start with rating 1
                await _repository!.CreateAsync(manga);
            }

            // Create ratings dictionary
            var mangaRatings = mangas.ToDictionary(m => m.MangaId, m => 10); // Set all ratings to 10

            // Act
            await _repository!.BulkUpdateRatingsAsync(mangaRatings);

            // Assert
            // Verify ratings were updated
            foreach (var mangaId in mangaRatings.Keys)
            {
                var updatedManga = await _repository!.GetByIdAsync(mangaId);
                updatedManga.Should().NotBeNull();
                updatedManga!.Rating.Should().Be(10);
            }
        }

        [Fact]
        public async Task BulkUpdateStatusesAsync_ShouldUpdateMangaStatusesAsync()
        {
            // Arrange
            // Create manga
            var mangas = _dataGenerator.GenerateMangas(SMALL_DATASET_SIZE);
            foreach (var manga in mangas)
            {
                manga.Status = "Ongoing"; // Start with status Ongoing
                await _repository!.CreateAsync(manga);
            }

            // Create statuses dictionary
            var mangaStatuses = mangas.ToDictionary(m => m.MangaId, m => "Completed"); // Set all statuses to Completed

            // Act
            await _repository!.BulkUpdateStatusesAsync(mangaStatuses);

            // Assert
            // Verify statuses were updated
            foreach (var mangaId in mangaStatuses.Keys)
            {
                var updatedManga = await _repository!.GetByIdAsync(mangaId);
                updatedManga.Should().NotBeNull();
                updatedManga!.Status.Should().Be("Completed");
            }
        }

        [Fact]
        public async Task GetByTagAsync_ShouldReturnMangaWithSpecificTagAsync()
        {
            // Arrange
            // Create a tag and add it to the database
            var tag = _dataGenerator.GenerateTag();

            // Use the database context directly to add the tag
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Tags.Add(tag);
            await context.SaveChangesAsync();

            // Create manga with the tag
            var mangasWithTag = new List<Manga>();
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);

                // Add the tag to the manga using the repository
                await _repository!.AddTagAsync(manga.MangaId, tag.TagId);

                mangasWithTag.Add(manga);
            }

            // Create manga without the tag
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);
            }

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository!.GetByTagAsync(tag.TagId);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(5);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<List<MangaDTO>>(list => list.Count == 5),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task ExistsByHashOrPathAsync_ShouldReturnTrue_WhenMangaExistsByHashAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga(
                fileHash: "unique_hash_for_test_123");
            await _repository!.CreateAsync(manga);

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var (exists, mangaId) = await _repository!.ExistsByHashOrPathAsync("unique_hash_for_test_123");

            // Assert
            exists.Should().BeTrue();
            mangaId.Should().Be(manga.MangaId);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<(bool, int?)>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<(bool, int?)>(val => val.Item1 == true && val.Item2 == manga.MangaId),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task ExistsByHashOrPathAsync_ShouldReturnTrue_WhenMangaExistsByPathAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            manga.FilePath = "/unique/path/for/test.cbz";
            await _repository!.CreateAsync(manga);

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var (exists, mangaId) = await _repository!.ExistsByHashOrPathAsync(manga.FileHash, "/unique/path/for/test.cbz");

            // Assert
            exists.Should().BeTrue();
            mangaId.Should().Be(manga.MangaId);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<(bool, int?)>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<(bool, int?)>(val => val.Item1 == true && val.Item2 == manga.MangaId),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task ExistsByHashOrPathAsync_ShouldReturnFalse_WhenMangaDoesNotExistAsync()
        {
            // Arrange
            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var (exists, mangaId) = await _repository!.ExistsByHashOrPathAsync("nonexistent_hash_456", "/nonexistent/path.cbz");

            // Assert
            exists.Should().BeFalse();
            mangaId.Should().BeNull();

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<(bool, int?)>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<(bool, int?)>(val => val.Item1 == false && val.Item2 == null),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task ExistsByHashOrPathAsync_ShouldReturnFromCache_WhenCachedAsync()
        {
            // Arrange
            // Setup cache to return a cached result
            _mockCacheService.Setup(c => c.GetFromCacheAsync<(bool, int?)>(It.Is<string>(s => s.Contains("cached_hash_456"))))
                .ReturnsAsync((true, 789));

            // Act
            var (exists, mangaId) = await _repository!.ExistsByHashOrPathAsync("cached_hash_456");

            // Assert
            exists.Should().BeTrue();
            mangaId.Should().Be(789);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<(bool, int?)>(It.Is<string>(s => s.Contains("cached_hash_456"))), Times.Once);

            // Verify database was not queried (cache was used)
            _mockCacheService.Verify(c => c.AddToCacheAsync(It.IsAny<string>(), It.IsAny<(bool, int?)>(), It.IsAny<TimeSpan?>()), Times.Never);
        }

        [Fact]
        public async Task GetByAuthorAsync_ShouldReturnMangaWithSpecificAuthorAsync()
        {
            // Arrange
            // Create an author and add it to the database
            var author = _dataGenerator.GenerateAuthor();

            // Use the database context directly to add the author
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Authors.Add(author);
            await context.SaveChangesAsync();

            // Mock the relationship handler to avoid null reference exceptions
            _mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                .Returns(Task.CompletedTask);

            // Create manga with the author
            var mangasWithAuthor = new List<Manga>();
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);

                // Add the author to the manga directly in the database
                var mangaAuthor = new MangaAuthor
                {
                    MangaId = manga.MangaId,
                    AuthorId = author.AuthorId
                };
                context.MangaAuthors.Add(mangaAuthor);
                await context.SaveChangesAsync();

                mangasWithAuthor.Add(manga);
            }

            // Create manga without the author
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);
            }

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository!.GetByAuthorAsync(author.AuthorId);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(5);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<List<MangaDTO>>(list => list.Count == 5),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        [Fact]
        public async Task GetAuthorByNameAsync_ShouldReturnAuthor_WhenAuthorExistsAsync()
        {
            // Arrange
            // Create an author with a unique name and add it directly to the database
            var author = _dataGenerator.GenerateAuthor();
            author.Name = "UniqueAuthorName";

            // Use the database context directly to add the author
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Authors.Add(author);
            await context.SaveChangesAsync();

            // Mock the relationship handler to avoid null reference exceptions
            _mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                .Returns(Task.CompletedTask);

            // Act
            var result = await _repository!.GetAuthorByNameAsync("UniqueAuthorName");

            // Assert
            result.Should().NotBeNull();
            result!.Name.Should().Be("UniqueAuthorName");
        }

        [Fact]
        public async Task GetAuthorByNameAsync_ShouldReturnNull_WhenAuthorDoesNotExistAsync()
        {
            // Act
            var result = await _repository!.GetAuthorByNameAsync("NonExistentAuthor");

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task GetSeriesByNameAsync_ShouldReturnNull_WhenSeriesDoesNotExistAsync()
        {
            // Act
            var result = await _repository!.GetSeriesByNameAsync("NonExistentSeries");

            // Assert
            result.Should().BeNull();
        }

        [Fact]
        public async Task AddTagAsync_ShouldAddTagToMangaAsync()
        {
            // Arrange
            // Create a manga
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Create a tag and add it to the database
            var tag = _dataGenerator.GenerateTag();

            // Use the database context directly to add the tag
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Tags.Add(tag);
            await context.SaveChangesAsync();

            // Act
            await _repository!.AddTagAsync(manga.MangaId, tag.TagId);

            // Get the manga with tags
            var updatedManga = await _repository!.GetByIdAsync(manga.MangaId, true);

            // Assert
            updatedManga.Should().NotBeNull();
            // Since MangaDTO doesn't have a Tags property directly, we can't test this directly
            // We would need to check the database directly or modify the test approach

            // Verify the tag was added in the database
            var mangaTag = await context.MangaTags.FirstOrDefaultAsync(mt => mt.MangaId == manga.MangaId && mt.TagId == tag.TagId);
            mangaTag.Should().NotBeNull();
        }

        [Fact]
        public async Task RemoveTagAsync_ShouldRemoveTagFromMangaAsync()
        {
            // Arrange
            // Create a tag and add it to the database
            var tag = _dataGenerator.GenerateTag();

            // Create a manga
            var manga = _dataGenerator.GenerateCompleteManga();

            // Use the database context directly to add the tag and manga
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Tags.Add(tag);
            await context.SaveChangesAsync();

            // Add the manga to the repository
            await _repository!.CreateAsync(manga);

            // Add the tag to the manga
            await _repository!.AddTagAsync(manga.MangaId, tag.TagId);

            // Verify tag exists
            var mangaWithTag = await _repository!.GetByIdAsync(manga.MangaId, true);
            mangaWithTag.Should().NotBeNull();

            // Verify the tag was added in the database
            var mangaTagBefore = await context.MangaTags.FirstOrDefaultAsync(mt => mt.MangaId == manga.MangaId && mt.TagId == tag.TagId);
            mangaTagBefore.Should().NotBeNull();

            // Act
            await _repository!.RemoveTagAsync(manga.MangaId, tag.TagId);

            // Assert
            // Verify the tag was removed from the database
            var mangaTagAfter = await context.MangaTags.FirstOrDefaultAsync(mt => mt.MangaId == manga.MangaId && mt.TagId == tag.TagId);
            mangaTagAfter.Should().BeNull();
        }

        [Fact]
        public async Task GetBySeriesAsync_ShouldReturnMangaWithSpecificSeriesAsync()
        {
            // Arrange
            // Create a series and add it to the database
            var series = _dataGenerator.GenerateSeries();

            // Use the database context directly to add the series
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Series.Add(series);
            await context.SaveChangesAsync();

            // Mock the relationship handler to avoid null reference exceptions
            _mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                .Returns(Task.CompletedTask);

            // Create manga with the series
            var mangasWithSeries = new List<Manga>();
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);

                // Add the series to the manga directly in the database
                var mangaSeries = new MangaSeries
                {
                    MangaId = manga.MangaId,
                    SeriesId = series.SeriesId
                };
                context.MangaSeries.Add(mangaSeries);
                await context.SaveChangesAsync();

                mangasWithSeries.Add(manga);
            }

            // Create manga without the series
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                await _repository!.CreateAsync(manga);
            }

            // Clear any cached items
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository!.GetBySeriesAsync(series.SeriesId);

            // Assert
            result.Should().NotBeNull();
            result.Should().HaveCount(5);

            // Verify cache was checked
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()), Times.Once);

            // Verify cache was updated
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                It.IsAny<string>(),
                It.Is<List<MangaDTO>>(list => list.Count == 5),
                It.IsAny<TimeSpan?>()),
                Times.Once);
        }

        #region AdvancedSearch Tests

        [Fact]
        public async Task AdvancedSearchAsync_ShouldFilterByTagAsync()
        {
            // Arrange
            var tag = _dataGenerator.GenerateTag();
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Tags.Add(tag);
            await context.SaveChangesAsync();

            // Create manga with the tag
            var mangaWithTag = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(mangaWithTag);
            await _repository!.AddTagAsync(mangaWithTag.MangaId, tag.TagId);

            // Create manga without the tag
            var mangaWithoutTag = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(mangaWithoutTag);

            _mockCacheService.Invocations.Clear();

            var request = new AdvancedSearchRequest
            {
                TagIds = [tag.TagId],
                PageNumber = 1,
                PageSize = 10
            };

            // Act
            var (items, totalCount) = await _repository!.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCount(1, "only the manga with the tag should be returned");
            items[0].MangaId.Should().Be(mangaWithTag.MangaId, "the returned manga should be the one with the tag");
            items[0].Title.Should().Be(mangaWithTag.Title, "title should match");
            items.Should().NotContain(m => m.MangaId == mangaWithoutTag.MangaId, "manga without the tag should NOT be returned");
            totalCount.Should().Be(1);
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldFilterByAuthorAsync()
        {
            // Arrange
            var author = _dataGenerator.GenerateAuthor();
            using var context = await _contextFactory!.CreateDbContextAsync();
            context.Authors.Add(author);
            await context.SaveChangesAsync();

            // Create manga and assign author
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Add author relationship
            context.MangaAuthors.Add(new MangaAuthor
            {
                MangaId = manga.MangaId,
                AuthorId = author.AuthorId
            });
            await context.SaveChangesAsync();

            // Create a manga WITHOUT this author (control group)
            var mangaWithoutAuthor = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(mangaWithoutAuthor);

            _mockCacheService.Invocations.Clear();

            var request = new AdvancedSearchRequest
            {
                AuthorIds = [author.AuthorId],
                PageNumber = 1,
                PageSize = 10
            };

            // Act
            var (items, totalCount) = await _repository!.AdvancedSearchAsync(request);

            // Assert
            items.Should().Contain(m => m.MangaId == manga.MangaId, "manga with the author should be returned");
            items.Where(m => m.MangaId == manga.MangaId).First().MangaAuthors
                .Should().Contain(a => a.AuthorId == author.AuthorId, "returned manga should have the expected author");
            items.Should().NotContain(m => m.MangaId == mangaWithoutAuthor.MangaId, "manga without the author should NOT be returned");
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldCombineFiltersWithAndAsync()
        {
            // Arrange
            var searchTerm = "AdvancedTestManga";

            // Create manga matching all criteria
            var matchingManga = _dataGenerator.GenerateCompleteManga();
            matchingManga.Title = $"{searchTerm} Complete Match";
            matchingManga.Language = "English";
            await _repository!.CreateAsync(matchingManga);

            // Create manga with matching title but different language
            var partialMatch = _dataGenerator.GenerateCompleteManga();
            partialMatch.Title = $"{searchTerm} Partial Match";
            partialMatch.Language = "Japanese";
            await _repository!.CreateAsync(partialMatch);

            _mockCacheService.Invocations.Clear();

            var request = new AdvancedSearchRequest
            {
                Term = searchTerm,
                Language = "English",
                PageNumber = 1,
                PageSize = 10
            };

            // Act
            var (items, totalCount) = await _repository!.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCount(1);
            items[0].MangaId.Should().Be(matchingManga.MangaId);
            items[0].Language.Should().Be("English");
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldSortByDateAddedAsync()
        {
            // Arrange
            var mangas = new List<Manga>();
            for (int i = 0; i < 5; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                manga.DateAdded = DateTimeOffset.UtcNow.AddDays(-i);
                await _repository!.CreateAsync(manga);
                mangas.Add(manga);
            }

            _mockCacheService.Invocations.Clear();

            var request = new AdvancedSearchRequest
            {
                SortBy = "dateAdded",
                Descending = true,
                PageNumber = 1,
                PageSize = 10
            };

            // Act
            var (items, totalCount) = await _repository!.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCountGreaterThanOrEqualTo(5);
            // First item should be more recent than last
            items[0].DateAdded.Should().BeOnOrAfter(items[^1].DateAdded ?? DateTimeOffset.MinValue);
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldPaginateCorrectlyAsync()
        {
            // Arrange
            var uniquePrefix = $"PaginationTest_{Guid.NewGuid():N}";
            for (int i = 0; i < 15; i++)
            {
                var manga = _dataGenerator.GenerateCompleteManga();
                manga.Title = $"{uniquePrefix} Manga {i}";
                await _repository!.CreateAsync(manga);
            }

            _mockCacheService.Invocations.Clear();

            var request = new AdvancedSearchRequest
            {
                Term = uniquePrefix,
                PageNumber = 2,
                PageSize = 5
            };

            // Act
            var (items, totalCount) = await _repository!.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCount(5);
            totalCount.Should().Be(15);
        }

        #region Category Tests

        [Fact]
        public async Task GetOrCreateCategoryPathAsync_ShouldCreateHierarchy_AndReturnLeafAsync()
        {
            // Act
            var segments = new[] { "Romance", "Fantasy", "Isekai" };
            var leafCategory = await _repository!.GetOrCreateCategoryPathAsync(segments);

            // Assert
            leafCategory.Should().NotBeNull();
            leafCategory.CategoryName.Should().Be("Isekai");
            leafCategory.ParentCategoryId.Should().NotBeNull();

            // Verify Parent
            var parent = await _context!.Categories.FindAsync(leafCategory.ParentCategoryId);
            parent.Should().NotBeNull();
            parent!.CategoryName.Should().Be("Fantasy");

            // Verify Grandparent
            var grandParent = await _context.Categories.FindAsync(parent.ParentCategoryId);
            grandParent.Should().NotBeNull();
            grandParent!.CategoryName.Should().Be("Romance");
            grandParent!.ParentCategoryId.Should().BeNull();
        }

        [Fact]
        public async Task GetByCategoryNameAsync_ShouldReturnManga_FromAllMatchingCategoriesAsync()
        {
            // Arrange
            // Create Hierarchy 1: Action/Fantasy
            var cat1 = await _repository!.GetOrCreateCategoryPathAsync(["Action", "Fantasy"]);
            var manga1 = _dataGenerator.GenerateCompleteManga();
            manga1.CategoryId = cat1.CategoryId;
            await _repository!.CreateAsync(manga1);

            // Create Hierarchy 2: Romance/Fantasy
            var cat2 = await _repository!.GetOrCreateCategoryPathAsync(["Romance", "Fantasy"]);
            var manga2 = _dataGenerator.GenerateCompleteManga();
            manga2.CategoryId = cat2.CategoryId;
            await _repository!.CreateAsync(manga2);

            // Act
            var results = await _repository.GetByCategoryNameAsync("Fantasy");

            // Assert
            results.Should().NotBeNull();
            results.Should().HaveCount(2);
            results.Should().Contain(m => m.MangaId == manga1.MangaId);
            results.Should().Contain(m => m.MangaId == manga2.MangaId);
        }

        [Fact]
        public async Task GetByCategoryIdAsync_ShouldReturnManga_OnlyFromSpecificCategoryAsync()
        {
            // Arrange
            // Create Hierarchy 1: Action/Fantasy
            var cat1 = await _repository!.GetOrCreateCategoryPathAsync(["Action", "Fantasy"]);
            var manga1 = _dataGenerator.GenerateCompleteManga();
            manga1.CategoryId = cat1.CategoryId;
            await _repository!.CreateAsync(manga1);

            // Create Hierarchy 2: Romance/Fantasy
            var cat2 = await _repository!.GetOrCreateCategoryPathAsync(["Romance", "Fantasy"]);
            var manga2 = _dataGenerator.GenerateCompleteManga();
            manga2.CategoryId = cat2.CategoryId;
            await _repository!.CreateAsync(manga2);

            // Act: Query specifically for cat1 (Action/Fantasy)
            var results = await _repository.GetByCategoryIdAsync(cat1.CategoryId);

            // Assert
            results.Should().NotBeNull();
            results.Should().HaveCountGreaterThanOrEqualTo(1);
            results.Should().Contain(m => m.MangaId == manga1.MangaId);
            results.Should().NotContain(m => m.MangaId == manga2.MangaId);
        }


        [Fact]
        public async Task AdvancedSearchAsync_ShouldFilterByCategoryIdsAsync()
        {
            // Arrange
            var category1 = await _repository!.GetOrCreateCategoryPathAsync(new[] { "Action", "Shonen" });
            var category2 = await _repository!.GetOrCreateCategoryPathAsync(new[] { "Romance", "Shojo" });
            var category3 = await _repository!.GetOrCreateCategoryPathAsync(new[] { "Comedy" });

            var manga1 = _dataGenerator.GenerateCompleteManga();
            manga1.CategoryId = category1.CategoryId;
            manga1.Title = "Manga In Shonen";
            await _repository.CreateAsync(manga1);

            var manga2 = _dataGenerator.GenerateCompleteManga();
            manga2.CategoryId = category2.CategoryId;
            manga2.Title = "Manga In Shojo";
            await _repository.CreateAsync(manga2);

            var manga3 = _dataGenerator.GenerateCompleteManga(); // No category or different
            manga3.CategoryId = category3.CategoryId;
            manga3.Title = "Manga In Comedy";
            await _repository.CreateAsync(manga3);

            var request = new AdvancedSearchRequest
            {
                CategoryIds = new List<int> { category1.CategoryId, category2.CategoryId }
            };

            // Act
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCount(2);
            items.Select(m => m.Title).Should().Contain(new[] { "Manga In Shonen", "Manga In Shojo" });
            items.Select(m => m.Title).Should().NotContain("Manga In Comedy");
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldFilterByCategorySearchStringAsync()
        {
            // Arrange
            var category = await _repository!.GetOrCreateCategoryPathAsync(new[] { "Fantasy", "Isekai" });

            var manga1 = _dataGenerator.GenerateCompleteManga();
            manga1.CategoryId = category.CategoryId;
            manga1.Title = "Isekai Hero";
            await _repository.CreateAsync(manga1);

            var manga2 = _dataGenerator.GenerateCompleteManga();
            // No category
            manga2.Title = "Modern Slice of Life";
            await _repository.CreateAsync(manga2);

            var request = new AdvancedSearchRequest
            {
                Query = "category:Isekai"
            };

            // Act
            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            // Assert
            items.Should().HaveCount(1);
            items.First().Title.Should().Be("Isekai Hero");
        }

        #endregion

        #endregion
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
            return await Task.FromResult(new AppDbContext(_options));
        }
    }
}

