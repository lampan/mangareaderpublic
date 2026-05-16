using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Context;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    /// <summary>
    /// Performance tests with large datasets to measure how operations scale.
    /// These are marked as 'Stress' tests and excluded from regular test runs.
    /// Run with: dotnet test --filter "Category=Stress"
    /// </summary>
    [Trait("Category", "Stress")]
    [Trait("Category", "Performance")]
    public class LargeScalePerformanceTests : IntegrationTestBase
    {
        private readonly ITestOutputHelper _output;
        private IPerformanceMetricsService? _metricsService;

        // Scale test thresholds (100 entries)
        // Historical results (2025-12-22):
        // - Search Cold: ~71ms observed
        // - Search Warm: 0-1ms observed
        // - GetAll Cold: ~95ms observed
        // - GetAll Warm: ~2ms observed
        private const long ThresholdSearchCold100 = 200;      // Was 500ms
        private const long ThresholdSearchWarm100 = 10;       // Was 20ms
        private const long ThresholdGetAllCold100 = 150;      // Was 200ms
        private const long ThresholdGetAllWarm100 = 10;       // Was 20ms

        public LargeScalePerformanceTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
            _output = output;
        }

        private void SetupMetricsService()
        {
            var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger<PerformanceMetricsService>();
            _metricsService = new PerformanceMetricsService(logger);
        }

        /// <summary>
        /// Tests search performance with 100 manga entries - cold vs warm cache.
        /// </summary>
        [Fact]
        public async Task MeasureSearchPerformanceWith100Entries()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Interfaces.IMangaRepository>();

            // Seed with 100 manga entries
            await DatabaseHelper.ClearAllData(dbContext);
            var dataGenerator = new MangaTestDataGenerator();
            Output.WriteLine("Seeding database with 100 manga entries...");
            var stopwatch = Stopwatch.StartNew();
            await DatabaseHelper.CreateSchemaWithTestData(dbContext, dataGenerator, 100);
            stopwatch.Stop();
            Output.WriteLine($"Seeding completed in {stopwatch.ElapsedMilliseconds}ms\n");

            Output.WriteLine("===== SEARCH PERFORMANCE WITH 100 ENTRIES =====\n");

            var searchTerms = new[] { "Test", "Manga", "Special", "Collection", "Volume" };

            foreach (var term in searchTerms)
            {
                // Cold search (no cache)
                stopwatch.Restart();
                var result1 = await mangaRepository.SearchAsync(term, 1, 20);
                stopwatch.Stop();
                var coldTime = stopwatch.ElapsedMilliseconds;

                // Warm search (cached)
                stopwatch.Restart();
                var result2 = await mangaRepository.SearchAsync(term, 1, 20);
                stopwatch.Stop();
                var warmTime = stopwatch.ElapsedMilliseconds;

                Output.WriteLine($"Search '{term}': Cold={coldTime}ms, Warm={warmTime}ms, Speedup={GetSpeedup(coldTime, warmTime)}x, Results={result1.Count}");
            }

            Output.WriteLine("\n=== AGGREGATE SEARCH TEST ===\n");

            // Aggregate: Multiple cold searches
            stopwatch.Restart();
            foreach (var term in searchTerms)
            {
                await mangaRepository.SearchAsync(term, 1, 20);
            }
            stopwatch.Stop();
            var totalColdTime = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"5 Cold searches total: {totalColdTime}ms (avg: {totalColdTime / 5}ms each)");

            // Aggregate: Multiple warm searches (all should be cached)
            stopwatch.Restart();
            foreach (var term in searchTerms)
            {
                await mangaRepository.SearchAsync(term, 1, 20);
            }
            stopwatch.Stop();
            var totalWarmTime = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"5 Warm searches total: {totalWarmTime}ms (avg: {totalWarmTime / 5}ms each)");
            Output.WriteLine($"Aggregate Speedup: {GetSpeedup(totalColdTime, totalWarmTime)}x");

            Output.WriteLine("\n============================================\n");

            // Assert cold search is under threshold
            Assert.True(totalColdTime < ThresholdSearchCold100 * 5,
                $"Total cold search time ({totalColdTime}ms) exceeded threshold ({ThresholdSearchCold100 * 5}ms)");

            // Assert warm is under threshold
            Assert.True(totalWarmTime < ThresholdSearchWarm100 * 5,
                $"Total warm search time ({totalWarmTime}ms) exceeded threshold ({ThresholdSearchWarm100 * 5}ms)");
        }

        /// <summary>
        /// Tests GetAll performance with 100 manga entries - cold vs warm cache.
        /// </summary>
        [Fact]
        public async Task MeasureGetAllPerformanceWith100Entries()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Interfaces.IMangaRepository>();

            // Seed with 100 manga entries
            await DatabaseHelper.ClearAllData(dbContext);
            var dataGenerator = new MangaTestDataGenerator();
            Output.WriteLine("Seeding database with 100 manga entries...");
            var stopwatch = Stopwatch.StartNew();
            await DatabaseHelper.CreateSchemaWithTestData(dbContext, dataGenerator, 100);
            stopwatch.Stop();
            Output.WriteLine($"Seeding completed in {stopwatch.ElapsedMilliseconds}ms\n");

            Output.WriteLine("===== GET ALL PERFORMANCE WITH 100 ENTRIES =====\n");

            // Cold GetAll
            stopwatch.Restart();
            var result1 = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var coldTime = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"GetAllAsync (cold): {coldTime}ms, Count={result1.Count}");

            // Warm GetAll
            stopwatch.Restart();
            var result2 = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var warmTime = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"GetAllAsync (warm): {warmTime}ms, Count={result2.Count}");

            Output.WriteLine($"\nSpeedup: {GetSpeedup(coldTime, warmTime)}x");

            // Multiple warm calls
            Output.WriteLine("\n=== CONSISTENCY TEST (10 warm calls) ===\n");
            var warmTimes = new List<long>();
            for (int i = 0; i < 10; i++)
            {
                stopwatch.Restart();
                await mangaRepository.GetAllAsync();
                stopwatch.Stop();
                warmTimes.Add(stopwatch.ElapsedMilliseconds);
            }
            Output.WriteLine($"Warm call times: [{string.Join(", ", warmTimes)}]ms");
            var avgWarm = warmTimes.Count > 0 ? warmTimes.Average() : 0;
            Output.WriteLine($"Average: {avgWarm:F1}ms");

            Output.WriteLine("\n==============================================\n");

            // Assertions
            Assert.True(coldTime < ThresholdGetAllCold100,
                $"Cold GetAll ({coldTime}ms) exceeded threshold ({ThresholdGetAllCold100}ms)");
            Assert.True(warmTime < ThresholdGetAllWarm100,
                $"Warm GetAll ({warmTime}ms) exceeded threshold ({ThresholdGetAllWarm100}ms)");
        }

        /// <summary>
        /// Tests paging performance with 100 entries.
        /// </summary>
        [Fact]
        public async Task MeasurePagingPerformanceWith100Entries()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Interfaces.IMangaRepository>();

            // Seed with 100 manga entries
            await DatabaseHelper.ClearAllData(dbContext);
            var dataGenerator = new MangaTestDataGenerator();
            Output.WriteLine("Seeding database with 100 manga entries...");
            var stopwatch = Stopwatch.StartNew();
            await DatabaseHelper.CreateSchemaWithTestData(dbContext, dataGenerator, 100);
            stopwatch.Stop();
            Output.WriteLine($"Seeding completed in {stopwatch.ElapsedMilliseconds}ms\n");

            Output.WriteLine("===== PAGING PERFORMANCE WITH 100 ENTRIES =====\n");

            var pageSizes = new[] { 10, 20, 50 };

            foreach (var pageSize in pageSizes)
            {
                int totalPages = (100 + pageSize - 1) / pageSize;

                // Cold: Fetch all pages
                stopwatch.Restart();
                for (int page = 1; page <= totalPages; page++)
                {
                    await mangaRepository.GetPagedAsync(page, pageSize);
                }
                stopwatch.Stop();
                var coldTime = stopwatch.ElapsedMilliseconds;

                // Warm: Fetch all pages again (should be cached)
                stopwatch.Restart();
                for (int page = 1; page <= totalPages; page++)
                {
                    await mangaRepository.GetPagedAsync(page, pageSize);
                }
                stopwatch.Stop();
                var warmTime = stopwatch.ElapsedMilliseconds;

                Output.WriteLine($"PageSize={pageSize}, Pages={totalPages}: Cold={coldTime}ms, Warm={warmTime}ms, Speedup={GetSpeedup(coldTime, warmTime)}x");
            }

            Output.WriteLine("\n==============================================\n");
        }

        private static string GetSpeedup(long cold, long warm)
        {
            if (warm == 0) return "∞";
            return ((double)cold / warm).ToString("F1");
        }
    }
}