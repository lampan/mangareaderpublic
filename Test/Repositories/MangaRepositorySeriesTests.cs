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
    public class MangaRepositorySeriesTests : IAsyncLifetime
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

        public MangaRepositorySeriesTests(PostgreSqlContainerFixture fixture)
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
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();

            await _fixture.CleanDatabaseAsync(_context);

            _repository = new MangaRepository(
                new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger),
                _logger,
                _mockCacheService.Object,
                _mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);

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
        public async Task GetBySeriesAsync_ShouldReturnMangaWithSeries()
        {
            // Arrange
            var manga = await _repository!.GetByIdAsync(1);
            manga.Should().NotBeNull();

            // Create a series using the test data generator
            var generatedSeries = _dataGenerator.GenerateSeries();

            Series series;
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                series = new Series { Name = generatedSeries.Name };
                context.Series.Add(series);
                await context.SaveChangesAsync();

                // Create the manga-series relationship
                var mangaSeries = new MangaSeries { MangaId = manga!.MangaId, SeriesId = series.SeriesId };
                context.MangaSeries.Add(mangaSeries);
                await context.SaveChangesAsync();
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository.GetBySeriesAsync(series.SeriesId);

            // Assert
            result.Should().NotBeEmpty();
            result.Should().Contain(m => m.MangaId == manga!.MangaId);

            // Verify cache was checked and updated
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>($"manga:series:{series.SeriesId}"), Times.Once);
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                $"manga:series:{series.SeriesId}",
                It.IsAny<List<MangaDTO>>(),
                It.IsAny<TimeSpan>()),
                Times.Once);

            // Cleanup
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var mangaSeriesToRemove = await context.MangaSeries
                    .FirstOrDefaultAsync(ms => ms.MangaId == manga!.MangaId && ms.SeriesId == series.SeriesId);
                if (mangaSeriesToRemove != null)
                {
                    context.MangaSeries.Remove(mangaSeriesToRemove);
                    await context.SaveChangesAsync();
                }

                var seriesToRemove = await context.Series.FirstOrDefaultAsync(s => s.SeriesId == series.SeriesId);
                if (seriesToRemove != null)
                {
                    context.Series.Remove(seriesToRemove);
                    await context.SaveChangesAsync();
                }
            }
        }
    }
}