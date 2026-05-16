using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Data.Models;
using MangaReaderV3API.Data.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Testcontainers.PostgreSql;
using Xunit;
using Xunit.Abstractions;
using MangaReaderAPI.Services.Interfaces;
using MangaReaderAPI.Data.Services;
using Hangfire;

namespace Test.Repositories
{
    [Trait("Category", "ContextTests")]
    [Collection("PostgreSqlContainer")]
    public class CategoryContextTests : IAsyncLifetime
    {
        private readonly PostgreSqlContainerFixture _fixture;
        private AppDbContext? _context;
        private IDbContextFactory<AppDbContext>? _contextFactory;
        private MangaRepository? _repository;
        private DatabaseQuery<Manga>? _dbQuery;
        private readonly ILogger<MangaRepository> _logger;
        private readonly ILogger<DatabaseQuery<Manga>> _dbQueryLogger;
        private readonly Mock<ICacheService> _mockCacheService;
        private readonly Mock<IMangaRelationshipHandler> _mockRelationshipHandler;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private readonly ITestOutputHelper _testOutput;

        public CategoryContextTests(PostgreSqlContainerFixture fixture, ITestOutputHelper testOutput)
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
        }

        public async Task InitializeAsync()
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(_fixture.PostgreSqlContainer.GetConnectionString())
                .Options;

            _contextFactory = new TestDbContextFactory(options);
            _context = await _contextFactory.CreateDbContextAsync();
            await _fixture.CleanDatabaseAsync(_context);

            _dbQuery = new DatabaseQuery<Manga>(_contextFactory, _dbQueryLogger);
            _repository = new MangaRepository(
                _dbQuery,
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
        public async Task GetOrCreateCategory_And_SubsequentCall_ShouldShareContextWithoutDisposal()
        {
            // This test verifies that GetOrCreateCategoryPathAsync does NOT dispose the context it retrieves from DatabaseQuery,
            // allowing subsequent calls in the same async flow (which might share the context via AsyncLocal) to succeed.

            // Arrange
            var path = new List<string> { "ContextTest", "SubCategory" };

            // Act 1: Create Category (if this disposes the context, next step fails)
            var category = await _repository!.GetOrCreateCategoryPathAsync(path);

            // Assert 1
            category.Should().NotBeNull();
            category.CategoryName.Should().Be("SubCategory");

            // Act 2: Perform another DB operation that uses DatabaseQuery (which reuses the context if present)
            // We'll create a Manga using normal CreateAsync which calls _dbQuery.AddAsync
            var manga = new Manga
            {
                Title = "Test Manga Context",
                FilePath = "/path/to/manga",
                FileHash = "hash123",
                CategoryId = category.CategoryId
            };

            // This call will crash if the context was disposed by the previous call
            await _repository.CreateAsync(manga);

            // Assert 2
            var exists = await _repository.ExistsAsync(manga.MangaId);
            exists.Should().BeTrue();
        }

        [Fact]
        public async Task MethodThatDisposesContext_ShouldNotBreakSubsequentRepositoryCalls()
        {
            // Arrange
            var category = await _repository!.GetOrCreateCategoryPathAsync(new[] { "DisposableCtx", "Child" });
            var manga = new Manga
            {
                Title = "Context Lifetime Regression",
                FilePath = "/path/to/context-lifetime.cbz",
                FileHash = "context-lifetime-hash",
                CategoryId = category.CategoryId
            };
            await _repository.CreateAsync(manga);

            // Act
            // GetByCategoryNameAsync currently uses `using var context = await _dbQuery.CreateContextAsync();`
            // and disposes the ambient DatabaseQuery context.
            var byCategory = await _repository.GetByCategoryNameAsync("DisposableCtx");
            var existsAfterDisposedFlow = await _repository.ExistsAsync(manga.MangaId);

            // Assert
            byCategory.Should().NotBeNull();
            existsAfterDisposedFlow.Should().BeTrue();
        }
    }
}
