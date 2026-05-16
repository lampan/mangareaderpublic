using DotNet.Testcontainers.Builders;
using FluentAssertions;
using Hangfire;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Interfaces;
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
    public class MangaRepositoryNavigationTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private TestDbContextFactory? _contextFactory;
        private MangaRepository? _repository;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<IMangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly MangaTestDataGenerator _dataGenerator;

        public MangaRepositoryNavigationTests(PostgreSqlContainerFixture fixture)
        {
            _fixture = fixture;
            var loggerFactory = new LoggerFactory();
            _logger = loggerFactory.CreateLogger<MangaRepository>();
            _dbQueryLogger = loggerFactory.CreateLogger<DatabaseQuery<Manga>>();

            _mockCacheService = new Mock<ICacheService>();
            _mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();
            _dataGenerator = new MangaTestDataGenerator();

            _mockCacheService.Setup(c => c.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                .ReturnsAsync((MangaDTO?)null);
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();

            // Use the shared base seed managed by the fixture
            await _fixture.EnsureBaseSeedAsync(db =>
            {
                new MangaTestDataGenerator().SeedBasicTestData(db);
                return Task.CompletedTask;
            });

            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);
        }

        public async Task DisposeAsync()
        {
            if (_context != null) await _context.DisposeAsync();
        }

        [Fact]
        public async Task GetByIdAsync_WithNavigationProperties_ShouldReturnPopulatedDTOAsync()
        {
            // Arrange
            // Use existing manga from base seed which has relationships
            var manga = await _context!.Mangas
                .Include(m => m.MangaTags).ThenInclude(mt => mt.Tag)
                .Include(m => m.MangaAuthors).ThenInclude(ma => ma.Author)
                .Include(m => m.MangaArtists).ThenInclude(ma => ma.Artist)
                .FirstAsync();

            // Act
            // Note: The method signature in IRepository might differ (e.g. IncludeNavigationProperties vs just GetByIdAsync with mapped DTOs)
            // Ideally GetByIdAsync returns a DTO which should have lists. 
            // Checking the test original code: it called _repository.GetByIdAsync(manga.MangaId, includeNavigationProperties: true);
            // I need to check if that overload exists. 
            // Assuming standard GetByIdAsync returns DTO with collections if mapped.
            // If the original test used a specific overload, I should stick to it or the standard one if that's what we test.
            // Looking at previous file views, MangaRepository uses GetByIdAsync(int id).
            // Wait, the viewed code had: var result = await _repository.GetByIdAsync(manga.MangaId, includeNavigationProperties: true);
            // Let's assume that method exists since it was in the code I viewed.
            // Given that GetByIdAsync has an includeNavigationProperties parameter (default false),
            // and we want to verify navigation properties, we must set it to true.
            var result = await _repository!.GetByIdAsync(manga.MangaId, includeNavigationProperties: true);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(manga.MangaId);
            result.Title.Should().Be(manga.Title);

            // Verify collections are populated
            result.MangaTags.Should().NotBeEmpty();
            result.MangaAuthors.Should().NotBeEmpty();
            result.MangaArtists.Should().NotBeEmpty();

            // Verify content matches seed (counts)
            result.MangaTags.Count.Should().Be(manga.MangaTags.Count);
            result.MangaAuthors.Count.Should().Be(manga.MangaAuthors.Count);
            result.MangaArtists.Count.Should().Be(manga.MangaArtists.Count);
        }

        [Fact]
        public async Task GetByIdAsync_WithoutNavigationProperties_ShouldReturnEmptyCollectionsAsync()
        {
            // Arrange
            // Use existing manga from base seed
            var manga = await _context!.Mangas.FirstAsync();

            // Act
            var result = await _repository!.GetByIdAsync(manga.MangaId, includeNavigationProperties: false);

            // Assert
            result.Should().NotBeNull();
            result!.MangaId.Should().Be(manga.MangaId);

            // Critical check: Navigation properties should be empty lists, NOT null
            // (Assuming the mapper initializes them as empty lists even if not populated from DB)
            result.MangaAuthors.Should().NotBeNull();
            result.MangaAuthors.Should().BeEmpty();

            result.MangaTags.Should().NotBeNull();
            result.MangaTags.Should().BeEmpty();

            result.MangaSeries.Should().NotBeNull();
            result.MangaSeries.Should().BeEmpty();
        }
    }
}