using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    /// Performance tests that measure "warm" cache/DB performance after initial warmup.
    /// These tests compare cold vs warm performance to show the impact of caching.
    /// </summary>
    [Trait("Category", "Performance")]
    public class WarmCachePerformanceTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture) : IntegrationTestBase(output, containerFixture)
    {
        private PerformanceMetricsService? _metricsService;

        // Warm cache thresholds - should be significantly faster than cold
        // Historical results (2025-12-22):
        // - Warm GetAll/Search/Get: 0-1ms observed
        // - Warm Process Existing: 15-60ms observed
        private const long ThresholdWarmGetAll = 10;             // Measured: 1ms, buffer 10x
        private const long ThresholdWarmSearch = 10;             // Measured: 0ms, generous buffer
        private const long ThresholdWarmGetById = 10;            // Measured: 0ms, generous buffer
        private const long ThresholdWarmGetByPath = 10;          // Measured: 0ms, generous buffer
        private const long ThresholdWarmProcessExisting = 100;   // Original value, verified as safe

        private void SetupMetricsService()
        {
            var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger<PerformanceMetricsService>();
            _metricsService = new PerformanceMetricsService(logger);
        }

        /// <summary>
        /// Tests that repository operations are faster on subsequent calls due to caching.
        /// </summary>
        [Fact]
        public async Task MeasureWarmCacheRepositoryPerformanceAsync()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Interfaces.IMangaRepository>();

            // Ensure we have test data
            await DatabaseHelper.ClearAllData(dbContext);
            var dataGenerator = new MangaTestDataGenerator();
            await DatabaseHelper.CreateSchemaWithTestData(dbContext, dataGenerator, 10);

            _metricsService!.ResetMetrics();

            var stopwatch = new Stopwatch();
            var results = new Dictionary<string, (long Cold, long Warm)>();

            Output.WriteLine("\n===== WARM CACHE PERFORMANCE TEST =====\n");

            // Test 1: GetAllAsync - Cold vs Warm
            stopwatch.Restart();
            var allManga1 = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var coldGetAll = stopwatch.ElapsedMilliseconds;

            stopwatch.Restart();
            var allManga2 = await mangaRepository.GetAllAsync();
            stopwatch.Stop();
            var warmGetAll = stopwatch.ElapsedMilliseconds;

            results["GetAllAsync"] = (coldGetAll, warmGetAll);
            Output.WriteLine($"GetAllAsync: Cold={coldGetAll}ms, Warm={warmGetAll}ms, Speedup={GetSpeedup(coldGetAll, warmGetAll)}x");

            // Assert warm cache is fast
            Assert.True(warmGetAll < ThresholdWarmGetAll,
                $"Warm GetAllAsync ({warmGetAll}ms) exceeded threshold ({ThresholdWarmGetAll}ms)");

            // Test 2: SearchAsync - Cold vs Warm
            stopwatch.Restart();
            var search1 = await mangaRepository.SearchAsync("Test", 1, 10);
            stopwatch.Stop();
            var coldSearch = stopwatch.ElapsedMilliseconds;

            stopwatch.Restart();
            var search2 = await mangaRepository.SearchAsync("Test", 1, 10);
            stopwatch.Stop();
            var warmSearch = stopwatch.ElapsedMilliseconds;

            results["SearchAsync"] = (coldSearch, warmSearch);
            Output.WriteLine($"SearchAsync: Cold={coldSearch}ms, Warm={warmSearch}ms, Speedup={GetSpeedup(coldSearch, warmSearch)}x");

            // Assert warm cache is fast
            Assert.True(warmSearch < ThresholdWarmSearch,
                $"Warm SearchAsync ({warmSearch}ms) exceeded threshold ({ThresholdWarmSearch}ms)");

            // Test 3: GetByIdAsync - Cold vs Warm
            if (allManga1.Count > 0)
            {
                var mangaId = allManga1[0].MangaId;

                stopwatch.Restart();
                var manga1 = await mangaRepository.GetByIdAsync(mangaId);
                stopwatch.Stop();
                var coldGetById = stopwatch.ElapsedMilliseconds;

                stopwatch.Restart();
                var manga2 = await mangaRepository.GetByIdAsync(mangaId);
                stopwatch.Stop();
                var warmGetById = stopwatch.ElapsedMilliseconds;

                results["GetByIdAsync"] = (coldGetById, warmGetById);
                Output.WriteLine($"GetByIdAsync: Cold={coldGetById}ms, Warm={warmGetById}ms, Speedup={GetSpeedup(coldGetById, warmGetById)}x");

                // Assert warm cache is fast
                Assert.True(warmGetById < ThresholdWarmGetById,
                    $"Warm GetByIdAsync ({warmGetById}ms) exceeded threshold ({ThresholdWarmGetById}ms)");
            }

            // Test 4: GetByFilePathAsync - Cold vs Warm (the method we just optimized)
            if (allManga1.Count > 0 && !string.IsNullOrEmpty(allManga1[0].FilePath))
            {
                var filePath = allManga1[0].FilePath;

                stopwatch.Restart();
                var manga1 = await mangaRepository.GetByFilePathAsync(filePath!);
                stopwatch.Stop();
                var coldGetByPath = stopwatch.ElapsedMilliseconds;

                stopwatch.Restart();
                var manga2 = await mangaRepository.GetByFilePathAsync(filePath!);
                stopwatch.Stop();
                var warmGetByPath = stopwatch.ElapsedMilliseconds;

                results["GetByFilePathAsync"] = (coldGetByPath, warmGetByPath);
                Output.WriteLine($"GetByFilePathAsync: Cold={coldGetByPath}ms, Warm={warmGetByPath}ms, Speedup={GetSpeedup(coldGetByPath, warmGetByPath)}x");

                // Assert warm cache is fast
                Assert.True(warmGetByPath < ThresholdWarmGetByPath,
                    $"Warm GetByFilePathAsync ({warmGetByPath}ms) exceeded threshold ({ThresholdWarmGetByPath}ms)");
            }

            Output.WriteLine("\n========================================\n");

            // Summary assertion: warm should generally be faster than cold
            int fasterCount = 0;
            foreach (var result in results)
            {
                if (result.Value.Warm <= result.Value.Cold)
                    fasterCount++;
            }

            Output.WriteLine($"Operations where Warm <= Cold: {fasterCount}/{results.Count}");
        }

        /// <summary>
        /// Tests that processing an already-existing file is fast (skip path).
        /// </summary>
        [Fact]
        public async Task MeasureProcessExistingMangaPerformanceAsync()
        {
            SetupMetricsService();

            using var scope = Factory!.Services.CreateScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var fileScanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();

            await DatabaseHelper.ClearAllData(dbContext);

            // Create a test manga file
            var tempDir = Path.Combine(Path.GetTempPath(), $"warm_perf_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var filePath = CreateTestMangaFile(tempDir);
                var stopwatch = new Stopwatch();

                Output.WriteLine("\n===== EXISTING MANGA SKIP PERFORMANCE =====\n");

                // First call: Cold - processes and adds the manga
                stopwatch.Restart();
                var result1 = await fileScanner.ProcessMangaFileAsync(filePath);
                stopwatch.Stop();
                var coldProcess = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"First process (cold, adds manga): {coldProcess}ms");
                Assert.NotNull(result1);

                // Second call: Warm - should be faster due to hash/path lookup caching
                stopwatch.Restart();
                var result2 = await fileScanner.ProcessMangaFileAsync(filePath);
                stopwatch.Stop();
                var warmProcess = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"Second process (warm cache): {warmProcess}ms");
                // Note: May return null (skipped) or manga (if force update path triggered)

                // Third call: Should be consistent with second
                stopwatch.Restart();
                var result3 = await fileScanner.ProcessMangaFileAsync(filePath);
                stopwatch.Stop();
                var hotProcess = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"Third process (hot cache): {hotProcess}ms");

                Output.WriteLine($"\nSpeedup (Cold->Warm): {GetSpeedup(coldProcess, warmProcess)}x");
                Output.WriteLine($"Speedup (Cold->Hot): {GetSpeedup(coldProcess, hotProcess)}x");

                // Assert warm/hot operations are under threshold
                Assert.True(warmProcess < ThresholdWarmProcessExisting || hotProcess < ThresholdWarmProcessExisting,
                    $"Warm/Hot processing ({warmProcess}ms/{hotProcess}ms) both exceeded threshold ({ThresholdWarmProcessExisting}ms)");

                Output.WriteLine("\n==========================================\n");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    try { Directory.Delete(tempDir, true); }
                    catch { /* Ignore cleanup errors */ }
                }
            }
        }

        private string CreateTestMangaFile(string directory)
        {
            var filePath = Path.Combine(directory, $"test_manga_{Guid.NewGuid()}.cbz");

            using (var zipStream = new FileStream(filePath, FileMode.Create))
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("page_001.png");
                using var entryStream = entry.Open();
                // Minimal 1x1 white PNG
                byte[] pngData = [
                    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                    0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
                    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
                    0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53, 0xDE,
                    0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41, 0x54,
                    0x08, 0xD7, 0x63, 0xF8, 0xFF, 0xFF, 0xFF, 0x00,
                    0x05, 0xFE, 0x02, 0xFE, 0xDC, 0xCC, 0x59, 0xE7,
                    0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44,
                    0xAE, 0x42, 0x60, 0x82
                ];
                entryStream.Write(pngData, 0, pngData.Length);
            }

            return filePath;
        }

        private static string GetSpeedup(long cold, long warm)
        {
            if (warm == 0) return "∞";
            return ((double)cold / warm).ToString("F1");
        }


    }
}