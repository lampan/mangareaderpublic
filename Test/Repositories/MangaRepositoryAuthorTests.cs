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
    public class MangaRepositoryAuthorTests : IAsyncLifetime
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

        public MangaRepositoryAuthorTests(PostgreSqlContainerFixture fixture)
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
            // Now we can get the connection string
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            // Create a context factory
            _contextFactory = new TestDbContextFactory(options);

            // Create a context for direct operations
            _context = await _contextFactory.CreateDbContextAsync();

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
        public async Task GetByAuthorAsync_ShouldReturnMangaWithAuthor()
        {
            // Arrange
            var manga = await _repository!.GetByIdAsync(1);
            manga.Should().NotBeNull();

            // Create an author using the test data generator
            var generatedAuthor = _dataGenerator.GenerateAuthor();

            Author author;
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                author = new Author { Name = generatedAuthor.Name, Description = generatedAuthor.Description };
                context.Authors.Add(author);
                await context.SaveChangesAsync();

                // Create the manga-author relationship
                var mangaAuthor = new MangaAuthor { MangaId = manga!.MangaId, AuthorId = author.AuthorId };
                context.MangaAuthors.Add(mangaAuthor);
                await context.SaveChangesAsync();
            }

            // Reset mock invocation counts
            _mockCacheService.Invocations.Clear();

            // Act
            var result = await _repository.GetByAuthorAsync(author.AuthorId);

            // Assert
            result.Should().NotBeEmpty();
            result.Should().Contain(m => m.MangaId == manga!.MangaId);

            // Verify cache was checked and updated
            _mockCacheService.Verify(c => c.GetFromCacheAsync<List<MangaDTO>>($"manga:author:{author.AuthorId}"), Times.Once);
            _mockCacheService.Verify(c => c.AddToCacheAsync(
                $"manga:author:{author.AuthorId}",
                It.IsAny<List<MangaDTO>>(),
                It.IsAny<TimeSpan>()),
                Times.Once);

            // Cleanup
            using (var context = await _contextFactory!.CreateDbContextAsync())
            {
                var mangaAuthorToRemove = await context.MangaAuthors
                    .FirstOrDefaultAsync(ma => ma.MangaId == manga!.MangaId && ma.AuthorId == author.AuthorId);
                if (mangaAuthorToRemove != null)
                {
                    context.MangaAuthors.Remove(mangaAuthorToRemove);
                    await context.SaveChangesAsync();
                }

                var authorToRemove = await context.Authors.FirstOrDefaultAsync(a => a.AuthorId == author.AuthorId);
                if (authorToRemove != null)
                {
                    context.Authors.Remove(authorToRemove);
                    await context.SaveChangesAsync();
                }
            }
        }
    }
}