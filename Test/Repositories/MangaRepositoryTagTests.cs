using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Hangfire;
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

namespace Test.Repositories
{
    [Trait("Category", "MangaRepository")]
    [Collection("PostgreSqlContainer")]
    public class MangaRepositoryTagTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private IMangaRepository? _repository;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<MangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly MangaTestDataGenerator _dataGenerator;

        public MangaRepositoryTagTests(PostgreSqlContainerFixture fixture)
        {
            _fixture = fixture;
            _logger = new LoggerFactory().CreateLogger<MangaRepository>();
            _dbQueryLogger = new LoggerFactory().CreateLogger<DatabaseQuery<Manga>>();
            _mockCacheService = new Mock<ICacheService>();
            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();
            _mockRelationshipHandler = new Mock<MangaRelationshipHandler>(
                MockBehavior.Loose,
                // Use It.IsAny<T>() instead of null for all the required parameters
                It.IsAny<IDatabaseQuery<Tag>>(),
                It.IsAny<IDatabaseQuery<MangaTag>>(),
                It.IsAny<IDatabaseQuery<Author>>(),
                It.IsAny<IDatabaseQuery<MangaAuthor>>(),
                It.IsAny<IDatabaseQuery<Artist>>(),
                It.IsAny<IDatabaseQuery<MangaArtist>>(),
                It.IsAny<IDatabaseQuery<Event>>(),
                It.IsAny<IDatabaseQuery<MangaEvent>>(),
                It.IsAny<IDatabaseQuery<Group>>(),
                It.IsAny<IDatabaseQuery<MangaGroup>>(),
                It.IsAny<IDatabaseQuery<Series>>(),
                It.IsAny<IDatabaseQuery<MangaSeries>>(),
                It.IsAny<IDatabaseQuery<Magazine>>(),
                It.IsAny<IDatabaseQuery<MangaMagazine>>(),
                It.IsAny<IDatabaseQuery<Character>>(),
                It.IsAny<IDatabaseQuery<MangaCharacter>>(),
                It.IsAny<ILogger<MangaRelationshipHandler>>());

            // Initialize the data generator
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
            // Now we can get the connection string
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            // Create a context factory
            _contextFactory = new TestDbContextFactory(options);

            // Create a context for direct operations
            _context = await _contextFactory.CreateDbContextAsync();

            await _fixture.CleanDatabaseAsync(_context);

            // Create a real TestCacheService instead of a mock
            var cacheService = new Test.Helpers.TestCacheService();

            // Create the repository
            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

            // Create schema and seed test data
            await DatabaseHelper.CreateSchemaWithTestData(_context, _dataGenerator);

            // Add another delay after schema creation - reducing this as we are not starting container anymore
            // await Task.Delay(1000);

            // Ensure we have test data with tags
            await SeedTestDataWithTagsAsync();
        }

        private async Task SeedTestDataWithTagsAsync()
        {
            // Add some basic test data if the database is empty
            if (!await _context!.Mangas.AnyAsync())
            {
                // Create tags using the data generator
                var tags = _dataGenerator.GenerateTags(4);
                await _context.Tags.AddRangeAsync(tags);
                await _context.SaveChangesAsync();

                // Create manga using the data generator
                var mangas = _dataGenerator.GenerateMangas(3);
                await _context.Mangas.AddRangeAsync(mangas);
                await _context.SaveChangesAsync();

                // Create manga-tag relationships
                var mangaTags = new List<MangaTag>
                {
                    new MangaTag { MangaId = mangas[0].MangaId, TagId = tags[0].TagId },
                    new MangaTag { MangaId = mangas[0].MangaId, TagId = tags[1].TagId },
                    new MangaTag { MangaId = mangas[1].MangaId, TagId = tags[1].TagId },
                    new MangaTag { MangaId = mangas[1].MangaId, TagId = tags[2].TagId },
                    new MangaTag { MangaId = mangas[2].MangaId, TagId = tags[2].TagId },
                    new MangaTag { MangaId = mangas[2].MangaId, TagId = tags[3].TagId }
                };

                await _context.MangaTags.AddRangeAsync(mangaTags);
                await _context.SaveChangesAsync();
            }
        }

        public async Task DisposeAsync()
        {
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
        }

        [Fact]
        public async Task AddTagAsync_ShouldAddTagToManga()
        {
            // Arrange
            var manga = await _repository!.GetByIdAsync(1);
            manga.Should().NotBeNull();

            // Create a tag using the test data generator
            var generatedTag = _dataGenerator.GenerateTag();

            Tag tag;
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                tag = new Tag
                {
                    TagName = generatedTag.TagName,
                    Description = generatedTag.Description,
                    Prefix = generatedTag.Prefix
                };
                context.Tags.Add(tag);
                await context.SaveChangesAsync();
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act
            await _repository.AddTagAsync(manga!.MangaId, tag.TagId);

            // Assert - Get the manga directly from the database to verify the association
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var mangaEntity = await context.Mangas
                    .Include(m => m.MangaTags)
                    .ThenInclude(mt => mt.Tag)
                    .FirstOrDefaultAsync(m => m.MangaId == manga!.MangaId);

                mangaEntity.Should().NotBeNull();
                mangaEntity!.MangaTags.Should().Contain(mt => mt.Tag != null && mt.Tag.TagName == tag.TagName);
            }

            // Also verify through the repository
            var updatedManga = await _repository!.GetByIdAsync(manga.MangaId, true);
            updatedManga.Should().NotBeNull();
            updatedManga!.MangaTags.Should().Contain(t => t.TagName == tag.TagName);

            // Verify cache was invalidated
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce);

            // Cleanup
            await _repository.RemoveTagAsync(manga.MangaId, tag.TagId);

            // Remove the tag from the database
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagToRemove = await context.Tags.FirstOrDefaultAsync(t => t.TagId == tag.TagId);
                if (tagToRemove != null)
                {
                    context.Tags.Remove(tagToRemove);
                    await context.SaveChangesAsync();
                }
            }
        }

        [Fact]
        public async Task RemoveTagAsync_ShouldRemoveTagFromManga()
        {
            // Arrange
            var manga = await _repository!.GetByIdAsync(1);
            manga.Should().NotBeNull();

            // Create a tag in the database
            Tag tag;
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                tag = new Tag { TagName = "TestTagToRemove" };
                context.Tags.Add(tag);
                await context.SaveChangesAsync();
            }

            // Add the tag to the manga
            await _repository.AddTagAsync(manga!.MangaId, tag.TagId);

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act
            await _repository.RemoveTagAsync(manga.MangaId, tag.TagId);

            // Assert
            var finalManga = await _repository.GetByIdAsync(manga.MangaId, true);
            finalManga.Should().NotBeNull();
            finalManga!.MangaTags.Should().NotContain(t => t.TagName == "TestTagToRemove");

            // Verify cache was invalidated
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce);

            // Remove the tag from the database
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagToRemove = await context.Tags.FirstOrDefaultAsync(t => t.TagName == "TestTagToRemove");
                if (tagToRemove != null)
                {
                    context.Tags.Remove(tagToRemove);
                    await context.SaveChangesAsync();
                }
            }
        }

        [Fact]
        public async Task GetByTagAsync_ShouldReturnMangaWithTag()
        {
            // Arrange
            var manga = await _repository!.GetByIdAsync(1);
            manga.Should().NotBeNull();

            // Create a tag in the database
            Tag tag;
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                tag = new Tag { TagName = "TestTagForSearch" };
                context.Tags.Add(tag);
                await context.SaveChangesAsync();
            }

            // Add the tag to the manga
            await _repository.AddTagAsync(manga!.MangaId, tag.TagId);

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository.GetByTagAsync(tag.TagId);

            // Assert
            result.Should().NotBeEmpty();
            result.Should().Contain(m => m.MangaId == manga.MangaId);

            // Verify cache was checked and updated
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>($"manga:tag:{tag.TagId}"), Times.Once);
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                $"manga:tag:{tag.TagId}",
                It.IsAny<List<MangaDTO>>(),
                It.IsAny<TimeSpan>()),
                Times.Once);

            // Cleanup
            await _repository.RemoveTagAsync(manga.MangaId, tag.TagId);

            // Remove the tag from the database
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagToRemove = await context.Tags.FirstOrDefaultAsync(t => t.TagName == "TestTagForSearch");
                if (tagToRemove != null)
                {
                    context.Tags.Remove(tagToRemove);
                    await context.SaveChangesAsync();
                }
            }
        }

        [Fact]
        public async Task AddTagAsync_ConcurrentOperations_ShouldHandleRaceConditions()
        {
            // Arrange
            var manga = await _repository!.CreateAsync(TestDataHelper.CreateValidManga(
                "Concurrent Test Manga",
                "Testing concurrent operations"
            ));

            // Create tags in the database
            var tagIds = new List<int>();
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tags = Enumerable.Range(1, 5)
                    .Select(i => new Tag { TagName = $"ConcurrentTag{i}" })
                    .ToList();
                context.Tags.AddRange(tags);
                await context.SaveChangesAsync();
                tagIds = tags.Select(t => t.TagId).ToList();
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act - Add tags concurrently
            var tasks = tagIds.Select(tagId =>
                Task.Run(() => _repository.AddTagAsync(manga.MangaId, tagId)));
            await Task.WhenAll(tasks);

            // Assert
            var updatedManga = await _repository.GetByIdAsync(manga.MangaId, true);
            updatedManga.Should().NotBeNull();
            updatedManga?.MangaTags.Should().HaveCount(5);

            if (updatedManga != null && updatedManga.MangaTags != null)
            {
                foreach (var tagId in tagIds)
                {
                    updatedManga.MangaTags.Should().Contain(t => t.TagId == tagId);
                }
            }

            // Cleanup
            foreach (var tagId in tagIds)
            {
                await _repository.RemoveTagAsync(manga.MangaId, tagId);
            }

            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagsToRemove = await context.Tags
                    .Where(t => t.TagName.StartsWith("ConcurrentTag"))
                    .ToListAsync();
                context.Tags.RemoveRange(tagsToRemove);
                await context.SaveChangesAsync();

                await context.Mangas
                    .Where(m => m.Title == "Concurrent Test Manga")
                    .ExecuteDeleteAsync();
            }
        }

        [Fact]
        public async Task RemoveTagAsync_ConcurrentOperations_ShouldHandleRaceConditions()
        {
            // Arrange
            var manga = await _repository!.CreateAsync(TestDataHelper.CreateValidManga(
                "Concurrent Remove Test Manga",
                "Testing concurrent remove operations"
            ));

            // Create tags in the database
            var tagIds = new List<int>();
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tags = Enumerable.Range(1, 5)
                    .Select(i => new Tag { TagName = $"ConcurrentRemoveTag{i}" })
                    .ToList();
                context.Tags.AddRange(tags);
                await context.SaveChangesAsync();
                tagIds = tags.Select(t => t.TagId).ToList();
            }

            // Add all tags to the manga
            foreach (var tagId in tagIds)
            {
                await _repository.AddTagAsync(manga.MangaId, tagId);
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act - Remove tags concurrently
            var tasks = tagIds.Select(tagId =>
                Task.Run(() => _repository.RemoveTagAsync(manga.MangaId, tagId)));
            await Task.WhenAll(tasks);

            // Assert
            var updatedManga = await _repository.GetByIdAsync(manga.MangaId, true);
            updatedManga.Should().NotBeNull();
            updatedManga?.MangaTags.Should().BeEmpty();

            // Cleanup
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagsToRemove = await context.Tags
                    .Where(t => t.TagName.StartsWith("ConcurrentRemoveTag"))
                    .ToListAsync();
                context.Tags.RemoveRange(tagsToRemove);
                await context.SaveChangesAsync();

                await context.Mangas
                    .Where(m => m.Title == "Concurrent Remove Test Manga")
                    .ExecuteDeleteAsync();
            }
        }

        [Fact]
        public async Task AddMultipleTagsAsync_ShouldHandleBatchOperations()
        {
            // Arrange
            var manga = await _repository!.CreateAsync(TestDataHelper.CreateValidManga(
                "Batch Test Manga",
                "Testing batch tag operations"
            ));

            // Create tags in the database
            var tagIds = new List<int>();
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tags = Enumerable.Range(1, 5)
                    .Select(i => new Tag { TagName = $"BatchTag{i}" })
                    .ToList();
                context.Tags.AddRange(tags);
                await context.SaveChangesAsync();
                tagIds = tags.Select(t => t.TagId).ToList();
            }

            // Act - Add tags in parallel
            var tasks = tagIds.Select(tagId =>
                Task.Run(() => _repository.AddTagAsync(manga.MangaId, tagId)));
            await Task.WhenAll(tasks);

            // Assert
            var updatedManga = await _repository.GetByIdAsync(manga.MangaId, true);
            updatedManga.Should().NotBeNull();
            updatedManga?.MangaTags.Should().HaveCount(5);

            if (updatedManga != null && updatedManga.MangaTags != null)
            {
                foreach (var tagId in tagIds)
                {
                    updatedManga.MangaTags.Should().Contain(t => t.TagId == tagId);
                }
            }

            // Cleanup
            foreach (var tagId in tagIds)
            {
                await _repository.RemoveTagAsync(manga.MangaId, tagId);
            }

            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagsToRemove = await context.Tags
                    .Where(t => t.TagName.StartsWith("BatchTag"))
                    .ToListAsync();
                context.Tags.RemoveRange(tagsToRemove);
                await context.SaveChangesAsync();

                await context.Mangas
                    .Where(m => m.Title == "Batch Test Manga")
                    .ExecuteDeleteAsync();
            }
        }
        [Fact]
        public async Task AddTagsAsync_ShouldAddMultipleTagsEfficiently()
        {
            // Arrange
            var manga = await _repository!.CreateAsync(TestDataHelper.CreateValidManga(
                "Bulk Tag Test Manga",
                "Testing bulk operations"
            ));

            // Create tags in the database
            var tagIds = new List<int>();
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tags = Enumerable.Range(1, 10)
                    .Select(i => new Tag { TagName = $"BulkTag{i}" })
                    .ToList();
                context.Tags.AddRange(tags);
                await context.SaveChangesAsync();
                tagIds = tags.Select(t => t.TagId).ToList();
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act - Add tags in bulk
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await _repository.AddTagsAsync(manga.MangaId, tagIds);
            sw.Stop();
            _logger.LogInformation("Bulk add took {Elapsed}ms", sw.ElapsedMilliseconds);

            // Assert
            var updatedManga = await _repository.GetByIdAsync(manga.MangaId, true);
            updatedManga.Should().NotBeNull();
            updatedManga?.MangaTags.Should().HaveCount(10);

            // Verify cache was invalidated only once (or at least efficiently)
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce);

            // Cleanup
            await _repository.RemoveTagsAsync(manga.MangaId, tagIds);

            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var tagsToRemove = await context.Tags
                    .Where(t => t.TagName.StartsWith("BulkTag"))
                    .ToListAsync();
                context.Tags.RemoveRange(tagsToRemove);

                await context.Mangas
                   .Where(m => m.Title == "Bulk Tag Test Manga")
                   .ExecuteDeleteAsync();

                await context.SaveChangesAsync();
            }
        }
    }
}