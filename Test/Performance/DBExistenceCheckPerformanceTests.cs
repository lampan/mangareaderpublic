using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using MangaReaderAPI.Data.Interfaces;
using MangaReaderAPI.Data.Models;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Test.Helpers;
using Test.Integration;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    /// <summary>
    /// Performance tests for DB existence checks in the scanner.
    /// These tests measure the current performance to establish a baseline,
    /// then can be used to verify improvements after optimization.
    /// </summary>
    [Trait("Category", "Performance")]
    public class DBExistenceCheckPerformanceTests : IntegrationTestBase
    {
        private const int EXISTENCE_CHECK_THRESHOLD_MS = 10; // Target: under 10ms (optimized FindExistingMangaInfoAsync observed at ~1-3ms)

        public DBExistenceCheckPerformanceTests(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        /// <summary>
        /// Measures the current performance of existence checks (BEFORE optimization).
        /// This establishes the baseline we're trying to improve.
        /// </summary>
        [Fact]
        public async Task MeasureCurrentExistenceCheckPerformance()
        {
            using var scope = Factory!.Services.CreateScope();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<IMangaRepository>();

            // Setup: Create test data
            var tempDir = Path.Combine(Path.GetTempPath(), $"db_perf_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var testFilePath = Path.Combine(tempDir, "test_manga.cbz");
                CreateTestArchive(testFilePath);
                var testHash = "test_hash_" + Guid.NewGuid().ToString("N");

                // Add some manga to the database first
                await DatabaseHelper.ClearAllData(scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Context.AppDbContext>());
                await SeedTestManga(mangaRepository, 10);

                var stopwatch = new Stopwatch();
                const int iterations = 20;

                Output.WriteLine("\n===== DB EXISTENCE CHECK PERFORMANCE (BEFORE OPTIMIZATION) =====");

                // Test 1: ExistsByHashOrPathAsync
                stopwatch.Restart();
                for (int i = 0; i < iterations; i++)
                {
                    await mangaRepository.ExistsByHashOrPathAsync(testHash, testFilePath, true);
                }
                stopwatch.Stop();
                var existsByHashOrPathTime = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"ExistsByHashOrPathAsync ({iterations}x): {existsByHashOrPathTime}ms ({existsByHashOrPathTime / iterations}ms avg)");

                // Test 2: GetByFilePathAsync
                stopwatch.Restart();
                for (int i = 0; i < iterations; i++)
                {
                    await mangaRepository.GetByFilePathAsync(testFilePath);
                }
                stopwatch.Stop();
                var getByFilePathTime = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"GetByFilePathAsync ({iterations}x): {getByFilePathTime}ms ({getByFilePathTime / iterations}ms avg)");

                // Test 3: SearchByFileHashAsync
                stopwatch.Restart();
                for (int i = 0; i < iterations; i++)
                {
                    await mangaRepository.SearchByFileHashAsync(testHash);
                }
                stopwatch.Stop();
                var searchByHashTime = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"SearchByFileHashAsync ({iterations}x): {searchByHashTime}ms ({searchByHashTime / iterations}ms avg)");

                // Test 4: Combined (simulates current scanner flow)
                stopwatch.Restart();
                for (int i = 0; i < iterations; i++)
                {
                    // Current flow: 3 separate queries
                    var (exists, mangaId) = await mangaRepository.ExistsByHashOrPathAsync(testHash, testFilePath, true);
                    if (!exists)
                    {
                        await mangaRepository.GetByFilePathAsync(testFilePath);
                    }
                    await mangaRepository.SearchByFileHashAsync(testHash);
                }
                stopwatch.Stop();
                var combinedTime = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"Combined 3-query flow ({iterations}x): {combinedTime}ms ({combinedTime / iterations}ms avg)");

                Output.WriteLine("\n===== BASELINE ESTABLISHED =====");
                Output.WriteLine($"Total time for {iterations} iterations of 3-query flow: {combinedTime}ms");
                Output.WriteLine($"Average per file: {combinedTime / iterations}ms");
                Output.WriteLine($"Target after optimization: < {EXISTENCE_CHECK_THRESHOLD_MS}ms per file");
                Output.WriteLine("================================\n");

                // Store baseline for comparison (this assertion will be updated after optimization)
                Assert.True(combinedTime > 0, "Performance measurement should be greater than 0");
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

        /// <summary>
        /// Tests the optimized single-query approach (AFTER optimization).
        /// This test will be updated once FindExistingMangaInfoAsync is implemented.
        /// </summary>
        [Fact]
        public async Task MeasureOptimizedExistenceCheckPerformance()
        {
            using var scope = Factory!.Services.CreateScope();
            var mangaRepository = scope.ServiceProvider.GetRequiredService<IMangaRepository>();

            var tempDir = Path.Combine(Path.GetTempPath(), $"db_perf_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var testFilePath = Path.Combine(tempDir, "test_manga.cbz");
                CreateTestArchive(testFilePath);
                var testHash = "test_hash_" + Guid.NewGuid().ToString("N");

                await DatabaseHelper.ClearAllData(scope.ServiceProvider.GetRequiredService<MangaReaderAPI.Data.Context.AppDbContext>());
                await SeedTestManga(mangaRepository, 10);

                var stopwatch = new Stopwatch();
                const int iterations = 20;

                Output.WriteLine("\n===== DB EXISTENCE CHECK PERFORMANCE (AFTER OPTIMIZATION) =====");

                // Test: Single optimized query
                stopwatch.Restart();
                for (int i = 0; i < iterations; i++)
                {
                    await mangaRepository.FindExistingMangaInfoAsync(testHash, testFilePath);
                }
                stopwatch.Stop();
                var optimizedTime = stopwatch.ElapsedMilliseconds;
                Output.WriteLine($"FindExistingMangaInfoAsync ({iterations}x): {optimizedTime}ms ({optimizedTime / iterations}ms avg)");

                // Assert performance threshold
                Assert.True(optimizedTime / iterations < EXISTENCE_CHECK_THRESHOLD_MS,
                    $"Optimized query should complete in under {EXISTENCE_CHECK_THRESHOLD_MS}ms per call");

                Output.WriteLine("✓ Optimization verified!");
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

        private async Task SeedTestManga(IMangaRepository repository, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var manga = new Manga
                {
                    Title = $"Test Manga {i}",
                    FilePath = $"/test/path/manga_{i}.cbz",
                    FileHash = $"hash_{i}_{Guid.NewGuid():N}",
                    FileSize = 1024 * (i + 1),
                    TotalPages = 10 + i,
                    DateAdded = DateTime.UtcNow,
                    DateUpdated = DateTime.UtcNow
                };
                await repository.CreateAsync(manga);
            }
        }

        private void CreateTestArchive(string path)
        {
            using var zipStream = new FileStream(path, FileMode.Create);
            using var archive = new ZipArchive(zipStream, ZipArchiveMode.Create);
            var entry = archive.CreateEntry("page_001.png");
            using var entryStream = entry.Open();
            entryStream.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, 0, 4); // PNG header stub
        }
    }
}