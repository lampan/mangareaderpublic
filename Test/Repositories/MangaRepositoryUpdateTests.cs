using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Hangfire;
using MangaReaderAPI.Data.Context;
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
    public class MangaRepositoryUpdateTests : IAsyncLifetime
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

        public MangaRepositoryUpdateTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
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
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();

            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });
        }

        public async Task DisposeAsync()
        {
            if (_context != null)
            {
                await _context.DisposeAsync();
            }
        }

        [Fact]
        public async Task GetByCategoryIdAsync_ShouldReturnManga_FromSubCategoriesAsync()
        {
            // Arrange
            // Create a hierarchy: Parent -> Child -> Grandchild
            var parentCat = new Category { CategoryName = "ParentCategory" };
            _context!.Categories.Add(parentCat);
            await _context.SaveChangesAsync();

            var childCat = new Category { CategoryName = "ChildCategory", ParentCategoryId = parentCat.CategoryId };
            _context.Categories.Add(childCat);
            await _context.SaveChangesAsync();

            var grandChildCat = new Category { CategoryName = "GrandChildCategory", ParentCategoryId = childCat.CategoryId };
            _context.Categories.Add(grandChildCat);
            await _context.SaveChangesAsync();

            // Add manga to each level
            var mangaParent = _dataGenerator.GenerateCompleteManga();
            mangaParent.CategoryId = parentCat.CategoryId;
            await _repository!.CreateAsync(mangaParent);

            var mangaChild = _dataGenerator.GenerateCompleteManga();
            mangaChild.CategoryId = childCat.CategoryId;
            await _repository!.CreateAsync(mangaChild);

            var mangaGrandChild = _dataGenerator.GenerateCompleteManga();
            mangaGrandChild.CategoryId = grandChildCat.CategoryId;
            await _repository!.CreateAsync(mangaGrandChild);

            // Act: Query for Parent Category
            var results = await _repository.GetByCategoryIdAsync(parentCat.CategoryId);

            // Assert
            results.Should().NotBeNull();
            results.Should().HaveCountGreaterThanOrEqualTo(3);
            results.Should().Contain(m => m.MangaId == mangaParent.MangaId);
            results.Should().Contain(m => m.MangaId == mangaChild.MangaId);
            results.Should().Contain(m => m.MangaId == mangaGrandChild.MangaId);
        }

        [Fact]
        public async Task UpdateMangaInfoAsync_ShouldHandleTagPrefixesAsync()
        {
            // Arrange
            var manga = _dataGenerator.GenerateCompleteManga();
            await _repository!.CreateAsync(manga);

            // Create existing tags to ensure we test adding/removing/keeping correctly
            var existingTag = new Tag { TagName = "ExistingTag" };
            _context!.Tags.Add(existingTag);
            await _context.SaveChangesAsync();
            await _repository.AddTagAsync(manga.MangaId, existingTag.TagId);

            // Prepare update info
            var updateInfo = new MangaInfo
            {
                Title = "Updated Title",
                TagNames = new List<string>
                {
                    "ExistingTag", // Should keep this (no prefix)
                    "female:prostitution", // Should parse prefix
                    "action" // Should add new tag (no prefix)
                }
            };

            // Act
            await _repository.UpdateMangaInfoAsync(manga.MangaId, updateInfo);

            // Assert
            var updatedManga = await _repository.GetByIdAsync(manga.MangaId, includeNavigationProperties: true);
            
            // Check basic update
            updatedManga!.Title.Should().Be("Updated Title");

            // Check tags
            updatedManga.MangaTags.Should().HaveCount(3);
            
            var tagNames = updatedManga.MangaTags.Select(mt => mt.TagName).ToList();
            tagNames.Should().Contain("ExistingTag");
            tagNames.Should().Contain("prostitution");
            tagNames.Should().Contain("action");

            // Check prefixes specifically
            var prostitutionTag = updatedManga.MangaTags.First(mt => mt.TagName == "prostitution");
            prostitutionTag.Prefix.Should().Be("female");

            var actionTag = updatedManga.MangaTags.First(mt => mt.TagName == "action");
            actionTag.Prefix.Should().BeNullOrEmpty();
        }

        [Fact]
        public async Task AdvancedSearchAsync_ShouldReturnManga_FromSubCategoriesAsync()
        {
            // Arrange
            // Create a hierarchy: Parent -> Child
            var parentCat = new Category { CategoryName = "AdvSearchParent" };
            _context!.Categories.Add(parentCat);
            await _context.SaveChangesAsync();

            var childCat = new Category { CategoryName = "AdvSearchChild", ParentCategoryId = parentCat.CategoryId };
            _context.Categories.Add(childCat);
            await _context.SaveChangesAsync();

            // Add manga to Child category
            var mangaChild = _dataGenerator.GenerateCompleteManga();
            mangaChild.CategoryId = childCat.CategoryId;
            await _repository!.CreateAsync(mangaChild);

            // Act: Advanced Search using Parent Category ID
            var request = new AdvancedSearchRequest
            {
                CategoryIds = new List<int> { parentCat.CategoryId },
                PageNumber = 1,
                PageSize = 10
            };

            var (items, totalCount) = await _repository.AdvancedSearchAsync(request);

            // Assert
            items.Should().NotBeNull();
            items.Should().Contain(m => m.MangaId == mangaChild.MangaId);
            totalCount.Should().BeGreaterThanOrEqualTo(1);
        }
    }
}
