using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    /// Stress tests with very large datasets (10k+ entries) to measure performance at scale.
    /// These are marked as 'Stress' tests and excluded from regular test runs.
    /// Run with: dotnet test --filter "Category=Stress"
    /// </summary>
    [Trait("Category", "Stress")]
    [Trait("Category", "Performance")]
    public class StressTests : IntegrationTestBase
    {
        private readonly ITestOutputHelper _output;
        private IPerformanceMetricsService? _metricsService;

        // Stress test thresholds (realistic for 10k entries)
        private const long ThresholdSearchCold10k = 500;       // Cold search with 10k entries (measured: ~56ms avg)
        private const long ThresholdSearchWarm10k = 20;        // Warm search with 10k entries (measured: ~0.2ms)
        private const long ThresholdGetAllCold10k = 1000;      // Cold GetAll with 10k entries (measured: ~283ms)
        private const long ThresholdGetAllWarm10k = 500;       // Warm GetAll with 10k entries (measured: ~180ms) - large payload

        public StressTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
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
        /// Stress test with 10,000 manga entries.
        /// This test takes a long time to run and should only be run when specifically requested.
        /// </summary>
        [Fact]
        public async Task MeasurePerformanceWith10kEntries()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Interfaces.IMangaRepository>();

            const int entryCount = 10000;

            Output.WriteLine($"\n===== STRESS TEST: {entryCount:N0} MANGA ENTRIES =====\n");

            // Seed with 10k manga entries
            await DatabaseHelper.ClearAllData(dbContext);
            var dataGenerator = new MangaTestDataGenerator();
            Output.WriteLine($"Seeding database with {entryCount:N0} manga entries...");
            var stopwatch = Stopwatch.StartNew();
            await DatabaseHelper.CreateSchemaWithTestData(dbContext, dataGenerator, entryCount);
            stopwatch.Stop();
            Output.WriteLine($"Seeding completed in {stopwatch.ElapsedMilliseconds:N0}ms ({stopwatch.ElapsedMilliseconds / 1000.0:F1}s)\n");

            // ===== GetAll Test =====
            Output.WriteLine("--- GetAll Performance ---");

            stopwatch.Restart();
            var allManga = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var coldGetAll = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"GetAllAsync (cold): {coldGetAll:N0}ms, Count={allManga.Count:N0}");

            stopwatch.Restart();
            var allManga2 = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var warmGetAll = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"GetAllAsync (warm): {warmGetAll:N0}ms, Count={allManga2.Count:N0}");
            Output.WriteLine($"Speedup: {GetSpeedup(coldGetAll, warmGetAll)}x\n");

            // ===== Search Test =====
            Output.WriteLine("--- Search Performance ---");

            var searchTerms = new[] { "Test", "Manga", "Vol", "Ch" };
            var coldSearchTimes = new List<long>();
            var warmSearchTimes = new List<long>();

            foreach (var term in searchTerms)
            {
                stopwatch.Restart();
                var result1 = await mangaRepository.SearchAsync(term, 1, 50);
                stopwatch.Stop();
                var coldTime = stopwatch.ElapsedMilliseconds;
                coldSearchTimes.Add(coldTime);

                stopwatch.Restart();
                var result2 = await mangaRepository.SearchAsync(term, 1, 50);
                stopwatch.Stop();
                var warmTime = stopwatch.ElapsedMilliseconds;
                warmSearchTimes.Add(warmTime);

                Output.WriteLine($"Search '{term}': Cold={coldTime:N0}ms, Warm={warmTime}ms, Speedup={GetSpeedup(coldTime, warmTime)}x, Results={result1.Count}");
            }

            Output.WriteLine($"\nAvg Cold Search: {coldSearchTimes.Average():F0}ms");
            Output.WriteLine($"Avg Warm Search: {warmSearchTimes.Average():F1}ms");

            // ===== Paging Test =====
            Output.WriteLine("\n--- Paging Performance ---");

            // Test fetching first 10 pages of 50 items
            stopwatch.Restart();
            for (int page = 1; page <= 10; page++)
            {
                await mangaRepository.GetPagedAsync(page, 50);
            }
            stopwatch.Stop();
            var coldPaging = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"Fetch 10 pages (cold): {coldPaging:N0}ms");

            stopwatch.Restart();
            for (int page = 1; page <= 10; page++)
            {
                await mangaRepository.GetPagedAsync(page, 50);
            }
            stopwatch.Stop();
            var warmPaging = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"Fetch 10 pages (warm): {warmPaging:N0}ms");
            Output.WriteLine($"Speedup: {GetSpeedup(coldPaging, warmPaging)}x");

            // ===== GetById Test =====
            Output.WriteLine("\n--- GetById Performance (random access) ---");

            var random = new Random(42); // Deterministic seed
            var randomIds = allManga.OrderBy(_ => random.Next()).Take(100).Select(m => m.MangaId).ToList();

            stopwatch.Restart();
            foreach (var id in randomIds.Take(50))
            {
                await mangaRepository.GetByIdAsync(id);
            }
            stopwatch.Stop();
            var coldGetById = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"50 GetById (cold): {coldGetById:N0}ms ({coldGetById / 50.0:F1}ms avg)");

            stopwatch.Restart();
            foreach (var id in randomIds.Take(50))
            {
                await mangaRepository.GetByIdAsync(id);
            }
            stopwatch.Stop();
            var warmGetById = stopwatch.ElapsedMilliseconds;
            Output.WriteLine($"50 GetById (warm): {warmGetById:N0}ms ({warmGetById / 50.0:F1}ms avg)");
            Output.WriteLine($"Speedup: {GetSpeedup(coldGetById, warmGetById)}x");

            // ===== Summary =====
            Output.WriteLine($"\n===== SUMMARY ({entryCount:N0} entries) =====");
            Output.WriteLine($"GetAll: Cold={coldGetAll:N0}ms → Warm={warmGetAll}ms ({GetSpeedup(coldGetAll, warmGetAll)}x)");
            Output.WriteLine($"Search (avg): Cold={coldSearchTimes.Average():F0}ms → Warm={warmSearchTimes.Average():F1}ms");
            Output.WriteLine($"Paging (10 pages): Cold={coldPaging:N0}ms → Warm={warmPaging}ms ({GetSpeedup(coldPaging, warmPaging)}x)");
            Output.WriteLine($"GetById (50 random): Cold={coldGetById:N0}ms → Warm={warmGetById}ms ({GetSpeedup(coldGetById, warmGetById)}x)");
            Output.WriteLine("==========================================\n");

            // Assertions
            Assert.True(coldGetAll < ThresholdGetAllCold10k,
                $"Cold GetAll ({coldGetAll}ms) exceeded threshold ({ThresholdGetAllCold10k}ms)");
            Assert.True(warmGetAll < ThresholdGetAllWarm10k,
                $"Warm GetAll ({warmGetAll}ms) exceeded threshold ({ThresholdGetAllWarm10k}ms)");
            Assert.True(warmSearchTimes.Average() < ThresholdSearchWarm10k,
                $"Avg Warm Search ({warmSearchTimes.Average():F1}ms) exceeded threshold ({ThresholdSearchWarm10k}ms)");
        }

        private static string GetSpeedup(long cold, long warm)
        {
            if (warm == 0) return "∞";
            return ((double)cold / warm).ToString("F1");
        }
    }
}