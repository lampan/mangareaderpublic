using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Hangfire;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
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
    public class MangaUpdateInfoTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private IMangaRepository? _repository;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<IMangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly ITestOutputHelper _testOutput;

        public MangaUpdateInfoTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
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
            _mockCacheService.Setup(c => c.GetFromCacheAsync<object>(It.IsAny<string>()))
                .ReturnsAsync((object?)null);
        }

        public async Task InitializeAsync()
        {
            // Create the context options
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            // Create a context factory
            _contextFactory = new TestDbContextFactory(options);

            // Create a context for direct operations
            _context = await _contextFactory.CreateDbContextAsync();

            await _fixture.CleanDatabaseAsync(_context);

            // Create the repository with the mock cache service instead of a real one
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
            // Dispose of the context
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldUpdateBasicProperties()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Create manga info with updated basic properties
            var mangaInfo = new MangaInfo
            {
                Manga = null,
                TagNames = null
            };

            // Set Title and Description using reflection since they have internal setters
            typeof(MangaInfo).GetProperty("Title")!.SetValue(mangaInfo, "Updated Title", null);
            typeof(MangaInfo).GetProperty("Description")!.SetValue(mangaInfo, "Updated Description", null);

            // Act
            var updatedManga = await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert
            updatedManga.Should().NotBeNull();
            updatedManga.Title.Should().Be("Updated Title");
            updatedManga.Description.Should().Be("Updated Description");
            updatedManga.DateUpdated.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

            // Verify cache was invalidated
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldUpdateMangaProperties()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Create updated manga object with UTC date
            var updatedMangaObj = new Manga
            {
                Publisher = "Updated Publisher",
                PublicationDate = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Language = "Updated Language",
                Status = "Updated Status"
            };

            // Create manga info with updated manga properties
            var mangaInfo = new MangaInfo
            {
                Manga = updatedMangaObj,
                TagNames = null
            };

            // Act
            var updatedManga = await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert
            updatedManga.Should().NotBeNull();
            updatedManga.Publisher.Should().Be("Updated Publisher");
            updatedManga.PublicationDate.Should().Be(new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
            updatedManga.Language.Should().Be("Updated Language");
            updatedManga.Status.Should().Be("Updated Status");
            updatedManga.DateUpdated.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldAddNewTags()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Make sure we clear out existing tags first so we don't have relationship issues
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var existingManga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .ThenInclude(mt => mt.Tag)
                    .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

                context.MangaTags.RemoveRange(existingManga!.MangaTags);
                await context.SaveChangesAsync();
            }

            // Create manga info with tags
            var mangaInfo = new MangaInfo
            {
                Manga = null,
                TagNames = new List<string> { "tag1", "tag2", "tag3", "tag4" }
            };

            // Act
            await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var updatedManga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .ThenInclude(mt => mt.Tag)
                    .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

                Assert.NotNull(updatedManga);
                Assert.Equal(4, updatedManga.MangaTags.Count);
                Assert.Contains(updatedManga.MangaTags, mt => mt.Tag.TagName == "tag1");
                Assert.Contains(updatedManga.MangaTags, mt => mt.Tag.TagName == "tag2");
                Assert.Contains(updatedManga.MangaTags, mt => mt.Tag.TagName == "tag3");
                Assert.Contains(updatedManga.MangaTags, mt => mt.Tag.TagName == "tag4");
            }

            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldRemoveExistingTags()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Add initial tags directly using the context
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                // Remove any existing tags first
                var existingManga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

                if (existingManga != null && existingManga.MangaTags != null)
                {
                    context.MangaTags.RemoveRange(existingManga.MangaTags);
                    await context.SaveChangesAsync();
                }

                // Create new tags
                var tag1 = new Tag { TagName = "InitialTag1" };
                var tag2 = new Tag { TagName = "InitialTag2" };
                var tag3 = new Tag { TagName = "InitialTag3" };

                context.Tags.AddRange(tag1, tag2, tag3);
                await context.SaveChangesAsync();

                // Add the tags to the manga
                context.MangaTags.AddRange(
                    new MangaTag { MangaId = manga.MangaId, TagId = tag1.TagId },
                    new MangaTag { MangaId = manga.MangaId, TagId = tag2.TagId },
                    new MangaTag { MangaId = manga.MangaId, TagId = tag3.TagId }
                );
                await context.SaveChangesAsync();
            }

            // Create manga info with updated tags (removing tag2, keeping tag1 and tag3)
            var mangaInfo = new MangaInfo
            {
                Manga = null,
                TagNames = ["InitialTag1", "InitialTag3"]
            };

            // Act
            var updatedManga = await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert - verify in database that tags were updated correctly
            using var verifyContext = await _contextFactory!.CreateDbContextAsync();
            var dbManga = await verifyContext.Mangas
                .Include(m => m.MangaTags)
                .ThenInclude(mt => mt.Tag)
                .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

            dbManga.Should().NotBeNull();
            dbManga!.MangaTags.Should().HaveCount(2);
            dbManga.MangaTags.Select(mt => mt.Tag.TagName).Should().Contain(["InitialTag1", "InitialTag3"]);
            dbManga.MangaTags.Select(mt => mt.Tag.TagName).Should().NotContain("InitialTag2");

            // Verify cache invalidation
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldAddAndRemoveTagsAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Add initial tags directly using the context
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                // Remove any existing tags first
                var existingManga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

                if (existingManga != null && existingManga.MangaTags != null)
                {
                    context.MangaTags.RemoveRange(existingManga.MangaTags);
                    await context.SaveChangesAsync();
                }

                // Create new tags
                var tag1 = new Tag { TagName = "ExistingTag1" };
                var tag2 = new Tag { TagName = "ExistingTag2" };

                context.Tags.AddRange(tag1, tag2);
                await context.SaveChangesAsync();

                // Add the tags to the manga
                context.MangaTags.AddRange(
                    new MangaTag { MangaId = manga.MangaId, TagId = tag1.TagId },
                    new MangaTag { MangaId = manga.MangaId, TagId = tag2.TagId }
                );
                await context.SaveChangesAsync();
            }

            // Create manga info with updated tags (keeping tag1, removing tag2, adding a new tag)
            var mangaInfo = new MangaInfo
            {
                Manga = null,
                TagNames = ["ExistingTag1", "NewAddedTag"]
            };

            // Act
            var updatedManga = await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert - verify in database that tags were updated correctly
            using var verifyContext = await _contextFactory!.CreateDbContextAsync();
            var dbManga = await verifyContext.Mangas
                .Include(m => m.MangaTags)
                .ThenInclude(mt => mt.Tag)
                .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

            dbManga.Should().NotBeNull();
            dbManga!.MangaTags.Should().HaveCount(2);
            dbManga.MangaTags.Select(mt => mt.Tag.TagName).Should().Contain(["ExistingTag1", "NewAddedTag"]);
            dbManga.MangaTags.Select(mt => mt.Tag.TagName).Should().NotContain("ExistingTag2");

            // Verify cache invalidation
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldUpdateTagsAndPropertiesAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Add initial tags directly using the context
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                // Remove any existing tags first
                var existingManga = await context.Mangas
                    .Include(m => m.MangaTags)
                    .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

                if (existingManga != null && existingManga.MangaTags != null)
                {
                    context.MangaTags.RemoveRange(existingManga.MangaTags);
                    await context.SaveChangesAsync();
                }

                // Create new tags
                var tag1 = new Tag { TagName = "Tag1" };
                var tag2 = new Tag { TagName = "Tag2" };

                context.Tags.AddRange(tag1, tag2);
                await context.SaveChangesAsync();

                // Add the tags to the manga
                context.MangaTags.AddRange(
                    new MangaTag { MangaId = manga.MangaId, TagId = tag1.TagId },
                    new MangaTag { MangaId = manga.MangaId, TagId = tag2.TagId }
                );
                await context.SaveChangesAsync();
            }

            // Create updated manga object with UTC date
            var updatedMangaObj = new Manga
            {
                Publisher = "Combined Test Publisher",
                Language = "Combined Test Language",
                PublicationDate = new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc)
            };

            // Create manga info with updated properties and tags
            var mangaInfo = new MangaInfo
            {
                Manga = updatedMangaObj,
                TagNames = ["Tag1", "Tag3", "Tag4"] // Keep Tag1, remove Tag2, add Tag3 and Tag4
            };

            // Set Title and Description using reflection
            typeof(MangaInfo).GetProperty("Title")!.SetValue(mangaInfo, "Combined Test Title", null);
            typeof(MangaInfo).GetProperty("Description")!.SetValue(mangaInfo, "Combined Test Description", null);

            // Act
            var updatedManga = await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Verify in database that everything was updated correctly
            using var verifyContext = await _contextFactory!.CreateDbContextAsync();
            var dbManga = await verifyContext.Mangas
                .Include(m => m.MangaTags)
                .ThenInclude(mt => mt.Tag)
                .FirstOrDefaultAsync(m => m.MangaId == manga.MangaId);

            // Assert
            dbManga.Should().NotBeNull();
            dbManga!.Title.Should().Be("Combined Test Title");
            dbManga.Description.Should().Be("Combined Test Description");
            dbManga.Publisher.Should().Be("Combined Test Publisher");
            dbManga.Language.Should().Be("Combined Test Language");
            dbManga.DateUpdated.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));

            // Check tags
            dbManga.MangaTags.Should().HaveCount(3);
            var tagNames = dbManga.MangaTags.Select(mt => mt.Tag.TagName).ToList();
            tagNames.Should().Contain(["Tag1", "Tag3", "Tag4"]);
            tagNames.Should().NotContain("Tag2");

            // Verify cache invalidation
            _mockCacheService.Verify(c => c.InvalidateCachePatternAsync(It.IsAny<string>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldUpdateMetadataFields()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            var mangaInfo = new MangaInfo
            {
                Manga = new Manga
                {
                    Source = "AniList",
                    SourceUrl = "https://example.com/vault/abc123",
                    ExternalUrl = "https://example.com/vault/abc123",
                    Parodies = ["Parody A", "Parody B"],
                    Characters = ["Char X"],
                    Locations = ["https://example.com/vault/abc123"]
                }
            };

            // Act
            await _repository!.UpdateMangaInfoAsync(manga.MangaId, mangaInfo);

            // Assert — verify fields are persisted in the database
            using var verifyContext = await _contextFactory!.CreateDbContextAsync();
            var dbManga = await verifyContext.Mangas.FindAsync(manga.MangaId);

            dbManga.Should().NotBeNull();
            dbManga!.Source.Should().Be("AniList");
            dbManga.SourceUrl.Should().Be("https://example.com/vault/abc123");
            dbManga.ExternalUrl.Should().Be("https://example.com/vault/abc123");
            dbManga.Parodies.Should().BeEquivalentTo(["Parody A", "Parody B"]);
            dbManga.Characters.Should().BeEquivalentTo(["Char X"]);
            dbManga.Locations.Should().BeEquivalentTo(["https://example.com/vault/abc123"]);
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldThrowKeyNotFoundException_WhenMangaDoesNotExistAsync()
        {
            // Arrange
            var nonExistentId = 9999;
            var mangaInfo = new MangaInfo();

            // Act & Assert
            await Assert.ThrowsAsync<KeyNotFoundException>(async () =>
                await _repository!.UpdateMangaInfoAsync(nonExistentId, mangaInfo));
        }
    }
}