using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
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
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    [Trait("Category", "Performance")]
    public class RepositoryPerformanceTests : IntegrationTestBase, IDisposable
    {
        private readonly MangaRepository _repository;
        private readonly MangaTestDataGenerator _dataGenerator;
        private readonly ITestOutputHelper _output;
        private readonly IPerformanceMetrics _metrics;
        private readonly Mock<IBackgroundJobClient> _mockBackgroundJobClient;
        private PerformanceMetricsService? _metricsService;

        // Performance thresholds (in milliseconds) - tight limits based on Dec 2025 optimizations
        private const long ThresholdAddSingleManga = 15;        // <1ms observed
        private const long ThresholdGetAllManga = 50;           // ~10ms observed, relaxed to 50 for CI variability
        private const long ThresholdSearchManga = 50;           // ~4ms observed, relaxed to 50 for CI variability
        private const long ThresholdParallelSearches = 150;     // ~42ms observed
        private const long ThresholdParallelAdd = 25;           // <2ms observed

        public RepositoryPerformanceTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            _output = output;
            _dataGenerator = new MangaTestDataGenerator();
            _metrics = new TestPerformanceMetrics(output);

            // Create repository with the test database
            var dbContext = new AppDbContext(
                new DbContextOptionsBuilder<AppDbContext>()
                    .UseNpgsql(PostgreSqlContainer.GetConnectionString())
                    .Options);

            // Create mock services for the repository
            var mockCacheService = new Mock<ICacheService>();
            mockCacheService.Setup(m => m.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()))
                .ReturnsAsync((string key) => null);
            mockCacheService.Setup(m => m.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                .ReturnsAsync((string key) => null);
            mockCacheService.Setup(m => m.AddToCacheAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<TimeSpan?>()))
                .Returns(Task.CompletedTask);

            var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
            mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                .Returns(Task.CompletedTask);

            _mockBackgroundJobClient = new Mock<IBackgroundJobClient>();

            var mockDatabaseQuery = new Mock<IDatabaseQuery<Manga>>();
            mockDatabaseQuery.Setup(m => m.QueryAsync())
                .ReturnsAsync(dbContext.Mangas.AsQueryable());

            _repository = new MangaRepository(
                mockDatabaseQuery.Object,
                new LoggerFactory().CreateLogger<MangaRepository>(),
                mockCacheService.Object,
                mockRelationshipHandler.Object,
                _mockBackgroundJobClient.Object);
        }

        private void SetupMetricsService()
        {
            // Create a real performance metrics service for these tests
            var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger<PerformanceMetricsService>();
            _metricsService = new PerformanceMetricsService(logger);
        }

        [Fact]
        public async Task MeasureMangaRepositoryOperationsAsync()
        {
            try
            {
                // Setup metrics service
                SetupMetricsService();

                // Get the repository
                using var scope = Factory!.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Ensure database is clean
                await DatabaseHelper.ClearAllData(dbContext);

                // Create mock services for the repository
                var mockCacheService = new Mock<ICacheService>();
                mockCacheService.Setup(m => m.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()))
                    .ReturnsAsync((string key) => null);
                mockCacheService.Setup(m => m.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                    .ReturnsAsync((string key) => null);
                mockCacheService.Setup(m => m.AddToCacheAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<TimeSpan?>()))
                    .Returns(Task.CompletedTask);

                var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
                mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                    .Returns(Task.CompletedTask);

                var mockDatabaseQuery = new Mock<IDatabaseQuery<Manga>>();
                mockDatabaseQuery.Setup(m => m.QueryAsync())
                    .ReturnsAsync(dbContext.Mangas.AsQueryable());

                var mangaRepository = new MangaRepository(
                    mockDatabaseQuery.Object,
                    scope.ServiceProvider.GetRequiredService<ILogger<MangaRepository>>(),
                    mockCacheService.Object,
                    mockRelationshipHandler.Object,
                    _mockBackgroundJobClient.Object);

                // Reset metrics before starting
                _metricsService!.ResetMetrics();

                // Measure adding a single manga
                using (_metricsService.MeasureOperation("AddSingleManga"))
                {
                    var manga = CreateTestManga();
                    await mangaRepository.CreateAsync(manga);
                }

                // Measure adding multiple manga in sequence
                using (_metricsService.MeasureOperation("AddMultipleMangaSequential"))
                {
                    for (int i = 0; i < 5; i++)
                    {
                        var manga = CreateTestManga();
                        await mangaRepository.CreateAsync(manga);
                    }
                }

                // Measure getting all manga
                List<MangaDTO> allManga;
                using (_metricsService.MeasureOperation("GetAllManga"))
                {
                    allManga = [.. await mangaRepository.GetAllAsync()];
                }

                // Measure getting manga by ID
                if (allManga.Count != 0)
                {
                    var firstMangaId = allManga.First().MangaId;
                    using (_metricsService.MeasureOperation("GetMangaById"))
                    {
                        await mangaRepository.GetByIdAsync(firstMangaId);
                    }
                }

                // Measure searching manga
                using (_metricsService.MeasureOperation("SearchManga"))
                {
                    await mangaRepository.SearchAsync("Test", 1, 10);
                }

                // Output the results
                Output.WriteLine("\n===== MANGA REPOSITORY PERFORMANCE REPORT =====");
                var metrics = _metricsService.GetAllMetrics();
                foreach (var metric in metrics.OrderByDescending(m => m.Value))
                {
                    Output.WriteLine($"- {metric.Key}: {metric.Value}ms");
                }
                Output.WriteLine("==============================================\n");

                // Assert performance thresholds
                Assert.True(metrics.TryGetValue("AddSingleManga", out var addTime), "AddSingleManga metric not found");
                Assert.True(addTime < ThresholdAddSingleManga,
                    $"AddSingleManga ({addTime}ms) exceeded threshold ({ThresholdAddSingleManga}ms)");

                Assert.True(metrics.TryGetValue("GetAllManga", out var getAllTime), "GetAllManga metric not found");
                Assert.True(getAllTime < ThresholdGetAllManga,
                    $"GetAllManga ({getAllTime}ms) exceeded threshold ({ThresholdGetAllManga}ms)");

                Assert.True(metrics.TryGetValue("SearchManga", out var searchTime), "SearchManga metric not found");
                Assert.True(searchTime < ThresholdSearchManga,
                    $"SearchManga ({searchTime}ms) exceeded threshold ({ThresholdSearchManga}ms)");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error in MeasureMangaRepositoryOperations: {ex.GetType().Name}: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                }
                throw;
            }
        }

        [Fact]
        public async Task MeasureBulkCreatePerformanceAsync()
        {
            try
            {
                // Setup metrics service
                SetupMetricsService();

                // Get the repository
                using var scope = Factory!.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Ensure database is clean
                await DatabaseHelper.ClearAllData(dbContext);

                // Create mock services for the repository
                var mockCacheService = new Mock<ICacheService>();
                var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();

                var mangaRepository = new MangaRepository(
                    new DatabaseQuery<Manga>(scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>(), scope.ServiceProvider.GetRequiredService<ILogger<DatabaseQuery<Manga>>>()),
                    scope.ServiceProvider.GetRequiredService<ILogger<MangaRepository>>(),
                    mockCacheService.Object,
                    mockRelationshipHandler.Object,
                    _mockBackgroundJobClient.Object);

                const int BATCH_SIZE = 50;
                var mangas = _dataGenerator.GenerateMangas(BATCH_SIZE);
                var batch = mangas.Select(m => (m, new MangaRelations
                {
                    MangaTags = m.MangaTags?.ToList(),
                    MangaAuthors = m.MangaAuthors?.ToList(),
                    MangaArtists = m.MangaArtists?.ToList(),
                    MangaEvents = m.MangaEvents?.ToList(),
                    MangaGroups = m.MangaGroups?.ToList(),
                    MangaSeries = m.MangaSeries?.ToList(),
                    MangaMagazines = m.MangaMagazines?.ToList()
                })).ToList();

                // Reset metrics before starting
                _metricsService!.ResetMetrics();

                // Measure bulk create
                using (_metricsService.MeasureOperation("BulkCreateManga"))
                {
                    await mangaRepository.BulkCreateAsync(batch);
                }

                // Output the results
                var metrics = _metricsService.GetAllMetrics();
                var bulkTime = metrics["BulkCreateManga"];

                Output.WriteLine($"\n===== BULK CREATE PERFORMANCE REPORT =====");
                Output.WriteLine($"- BulkCreate ({BATCH_SIZE} items): {bulkTime}ms");
                Output.WriteLine($"==========================================\n");

                // Assert performance thresholds (Target: <200ms for 50 items to account for CI variability, typical: 20-80ms)
                Assert.True(bulkTime < 200, $"BulkCreate ({bulkTime}ms) exceeded target threshold (200ms)");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error in MeasureBulkCreatePerformance: {ex.GetType().Name}: {ex.Message}");
                throw;
            }
        }

        [Fact]
        public async Task MeasureBulkVsIndividualPerformanceAsync()
        {
            try
            {
                SetupMetricsService();
                using var scope = Factory!.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                var mockCacheService = new Mock<ICacheService>();
                var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();

                var mangaRepository = new MangaRepository(
                    new DatabaseQuery<Manga>(scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>(), scope.ServiceProvider.GetRequiredService<ILogger<DatabaseQuery<Manga>>>()),
                    scope.ServiceProvider.GetRequiredService<ILogger<MangaRepository>>(),
                    mockCacheService.Object,
                    mockRelationshipHandler.Object,
                    _mockBackgroundJobClient.Object);

                const int TEST_SIZE = 50;
                var mangas = _dataGenerator.GenerateMangas(TEST_SIZE);
                var batch = mangas.Select(m => (m, new MangaRelations
                {
                    MangaTags = m.MangaTags?.ToList(),
                    MangaAuthors = m.MangaAuthors?.ToList(),
                    MangaArtists = m.MangaArtists?.ToList()
                })).ToList();

                // 1. Measure Individual Creates
                await DatabaseHelper.ClearAllData(dbContext);
                _metricsService!.ResetMetrics();
                using (_metricsService.MeasureOperation("IndividualCreates"))
                {
                    foreach (var item in batch)
                    {
                        var m = item.m;
                        m.MangaId = 0;
                        await mangaRepository.CreateAsync(m);
                    }
                }

                // 2. Measure Bulk Create
                await DatabaseHelper.ClearAllData(dbContext);
                using (_metricsService.MeasureOperation("BulkCreate"))
                {
                    foreach (var item in batch) item.m.MangaId = 0;
                    await mangaRepository.BulkCreateAsync(batch);
                }

                var metrics = _metricsService.GetAllMetrics();
                var individualTime = metrics["IndividualCreates"];
                var bulkTime = metrics["BulkCreate"];
                double speedup = (double)individualTime / bulkTime;

                Output.WriteLine($"\n===== BULK VS INDIVIDUAL PERFORMANCE =====");
                Output.WriteLine($"- Individual Create ({TEST_SIZE} items): {individualTime}ms");
                Output.WriteLine($"- Bulk Create ({TEST_SIZE} items): {bulkTime}ms");
                Output.WriteLine($"- Speedup: {speedup:F2}x");
                Output.WriteLine($"==========================================\n");

                Assert.True(bulkTime < individualTime, "Bulk create should be faster than individual creates");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error in MeasureBulkVsIndividualPerformance: {ex.Message}");
                throw;
            }
        }

        [Fact]
        public async Task MeasureLargeScaleBulkCreatePerformanceAsync()
        {
            try
            {
                SetupMetricsService();
                using var scope = Factory!.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await DatabaseHelper.ClearAllData(dbContext);

                var mockCacheService = new Mock<ICacheService>();
                var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();

                var mangaRepository = new MangaRepository(
                    new DatabaseQuery<Manga>(scope.ServiceProvider.GetRequiredService<IDbContextFactory<AppDbContext>>(), scope.ServiceProvider.GetRequiredService<ILogger<DatabaseQuery<Manga>>>()),
                    scope.ServiceProvider.GetRequiredService<ILogger<MangaRepository>>(),
                    mockCacheService.Object,
                    mockRelationshipHandler.Object,
                    _mockBackgroundJobClient.Object);

                const int LARGE_BATCH_SIZE = 500;
                var mangas = _dataGenerator.GenerateMangas(LARGE_BATCH_SIZE);
                var batch = mangas.Select(m => (m, new MangaRelations
                {
                    MangaTags = m.MangaTags?.ToList(),
                    MangaAuthors = m.MangaAuthors?.ToList(),
                    MangaArtists = m.MangaArtists?.ToList()
                })).ToList();

                _metricsService!.ResetMetrics();
                using (_metricsService.MeasureOperation("LargeScaleBulkCreate"))
                {
                    await mangaRepository.BulkCreateAsync(batch);
                }

                var metrics = _metricsService.GetAllMetrics();
                var bulkTime = metrics["LargeScaleBulkCreate"];

                Output.WriteLine($"\n===== LARGE SCALE BULK PERFORMANCE =====");
                Output.WriteLine($"- BulkCreate ({LARGE_BATCH_SIZE} items): {bulkTime}ms");
                Output.WriteLine($"- Avg time per item: {(double)bulkTime / LARGE_BATCH_SIZE:F2}ms");
                Output.WriteLine($"========================================\n");

                // Assert performance thresholds (Target: <500ms for 500 items, last observed: 141ms)
                Assert.True(bulkTime < 500, $"Large scale bulk create ({bulkTime}ms) exceeded 500ms threshold");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error in MeasureLargeScaleBulkCreatePerformance: {ex.Message}");
                throw;
            }
        }

        [Fact]
        public async Task MeasureParallelOperationsAsync()
        {
            try
            {
                // Setup metrics service
                SetupMetricsService();

                // Get the repository
                using var scope = Factory!.Services.CreateScope();
                var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // Ensure database is clean
                await DatabaseHelper.ClearAllData(dbContext);

                // Create mock services for the repository
                var mockCacheService = new Mock<ICacheService>();
                mockCacheService.Setup(m => m.GetFromCacheAsync<List<MangaDTO>>(It.IsAny<string>()))
                    .ReturnsAsync((string key) => null);
                mockCacheService.Setup(m => m.GetFromCacheAsync<MangaDTO>(It.IsAny<string>()))
                    .ReturnsAsync((string key) => null);
                mockCacheService.Setup(m => m.AddToCacheAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<TimeSpan?>()))
                    .Returns(Task.CompletedTask);

                var mockRelationshipHandler = new Mock<IMangaRelationshipHandler>();
                mockRelationshipHandler.Setup(m => m.ProcessAllRelationshipsAsync(It.IsAny<Manga>(), It.IsAny<MangaRelations>()))
                    .Returns(Task.CompletedTask);

                var mockDatabaseQuery = new Mock<IDatabaseQuery<Manga>>();
                mockDatabaseQuery.Setup(m => m.QueryAsync())
                    .ReturnsAsync(dbContext.Mangas.AsQueryable());

                var mangaRepository = new MangaRepository(
                    mockDatabaseQuery.Object,
                    scope.ServiceProvider.GetRequiredService<ILogger<MangaRepository>>(),
                    mockCacheService.Object,
                    mockRelationshipHandler.Object,
                    _mockBackgroundJobClient.Object);

                // Reset metrics before starting
                _metricsService!.ResetMetrics();

                // Add some test data first
                for (int i = 0; i < 5; i++)
                {
                    var manga = CreateTestManga();
                    await mangaRepository.CreateAsync(manga);
                }

                // Measure adding multiple manga in parallel
                using (_metricsService.MeasureOperation("AddMultipleMangaParallel"))
                {
                    var tasks = new List<Task>();
                    for (int i = 0; i < 5; i++)
                    {
                        var manga = CreateTestManga();
                        tasks.Add(mangaRepository.CreateAsync(manga));
                    }
                    await Task.WhenAll(tasks);
                }

                // Measure parallel searches
                using (_metricsService.MeasureOperation("ParallelSearches"))
                {
                    var searchTerms = new[] { "Test", "Manga", "Collection", "Special" };
                    var tasks = searchTerms.Select(term => mangaRepository.SearchAsync(term, 1, 10)).ToArray();
                    await Task.WhenAll(tasks);
                }

                // Output the results
                Output.WriteLine("\n===== PARALLEL OPERATIONS PERFORMANCE REPORT =====");
                var metrics = _metricsService.GetAllMetrics();
                foreach (var metric in metrics.OrderByDescending(m => m.Value))
                {
                    Output.WriteLine($"- {metric.Key}: {metric.Value}ms");
                }
                Output.WriteLine("=================================================\n");

                // Assert performance thresholds
                Assert.True(metrics.TryGetValue("ParallelSearches", out var parallelSearchTime), "ParallelSearches metric not found");
                Assert.True(parallelSearchTime < ThresholdParallelSearches,
                    $"ParallelSearches ({parallelSearchTime}ms) exceeded threshold ({ThresholdParallelSearches}ms)");

                Assert.True(metrics.TryGetValue("AddMultipleMangaParallel", out var parallelAddTime), "AddMultipleMangaParallel metric not found");
                Assert.True(parallelAddTime < ThresholdParallelAdd,
                    $"AddMultipleMangaParallel ({parallelAddTime}ms) exceeded threshold ({ThresholdParallelAdd}ms)");
            }
            catch (Exception ex)
            {
                Output.WriteLine($"Error in MeasureParallelOperations: {ex.GetType().Name}: {ex.Message}");
                if (ex.InnerException != null)
                {
                    Output.WriteLine($"Inner exception: {ex.InnerException.GetType().Name}: {ex.InnerException.Message}");
                }
                throw;
            }
        }

        private Manga CreateTestManga()
        {
            return _dataGenerator.GenerateManga(1).First();
        }

        public void Dispose()
        {
            GC.SuppressFinalize(this);
        }
    }

    public class PerformanceResult
    {
        public string OperationName { get; set; } = string.Empty;
        public long ElapsedMilliseconds { get; set; }
        public long ElapsedTicks { get; set; }
    }
}