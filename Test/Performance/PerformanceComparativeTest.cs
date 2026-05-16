using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
    /// Comparative test to see EXACTLY where the 260ms vs 3-6ms difference comes from
    /// </summary>
    [Trait("Category", "Performance")]
    public class PerformanceComparativeTest : IntegrationTestBase
    {
        public PerformanceComparativeTest(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        [Fact]
        public async Task CompareTestMethodologies()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"comparative_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var testFiles = CreateTestMangaFiles(tempDir, 3);

                Output.WriteLine("\n========== COMPARATIVE PERFORMANCE TEST ==========\n");

                // Method 1: Like MeasureFileProcessingPerformance (with PerformanceMetricsService)
                Output.WriteLine("--- METHOD 1: With PerformanceMetricsService ---");
                await TestWithMetricsService(testFiles[0]);

                // Method 2: Like ColdStartAnalysisTest (direct Stopwatch)
                Output.WriteLine("\n--- METHOD 2: Direct Stopwatch ---");
                await TestWithDirectStopwatch(testFiles[1]);

                // Method 3: Clean DB between tests
                Output.WriteLine("\n--- METHOD 3: With DB Clean (like warmup test) ---");
                await ContainerFixture.CleanDatabaseAsync(DbContext!);
                await TestWithDirectStopwatch(testFiles[2]);

                Output.WriteLine("\n================================================\n");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        private async Task TestWithMetricsService(string filePath)
        {
            var overallSw = Stopwatch.StartNew();

            // Mimic the exact setup from MeasureFileProcessingPerformance
            var sw1 = Stopwatch.StartNew();
            var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
            var logger = loggerFactory.CreateLogger<MangaReaderAPI.Services.PerformanceMetricsService>();
            var metricsService = new MangaReaderAPI.Services.PerformanceMetricsService(logger);
            sw1.Stop();
            Output.WriteLine($"  Setup metrics service: {sw1.ElapsedMilliseconds}ms");

            var sw2 = Stopwatch.StartNew();
            using var scope = Factory!.Services.CreateScope();
            var fileScanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();
            sw2.Stop();
            Output.WriteLine($"  Get fileScanner:       {sw2.ElapsedMilliseconds}ms");

            var sw3 = Stopwatch.StartNew();
            using (metricsService.MeasureOperation("ProcessFile"))
            {
                await fileScanner.ProcessMangaFileAsync(filePath);
            }
            sw3.Stop();

            overallSw.Stop();

            var metrics = metricsService.GetAllMetrics();
            var measuredTime = metrics.TryGetValue("ProcessFile", out var time) ? time : 0;

            Output.WriteLine($"  Measured time:         {measuredTime}ms (via PerformanceMetricsService)");
            Output.WriteLine($"  Direct stopwatch:      {sw3.ElapsedMilliseconds}ms");
            Output.WriteLine($"  Total (with setup):    {overallSw.ElapsedMilliseconds}ms");
        }

        private async Task TestWithDirectStopwatch(string filePath)
        {
            using var scope = Factory!.Services.CreateScope();
            var fileScanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();

            var sw = Stopwatch.StartNew();
            await fileScanner.ProcessMangaFileAsync(filePath);
            sw.Stop();

            Output.WriteLine($"  Processing time: {sw.ElapsedMilliseconds}ms");
        }

        private List<string> CreateTestMangaFiles(string directory, int count)
        {
            var files = new List<string>();
            for (int i = 0; i < count; i++)
            {
                var uniqueId = Guid.NewGuid().ToString();
                var filePath = Path.Combine(directory, $"test_manga_{uniqueId}.cbz");

                using (var zipStream = new FileStream(filePath, FileMode.Create))
                using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create))
                {
                    var entry = archive.CreateEntry($"page_{i + 1}.png");
                    using var entryStream = entry.Open();
                    byte[] pngData = {
                        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
                        0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
                        0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
                        0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41,
                        0x54, 0x08, 0xD7, 0x63, 0xF8, 0xFF, 0xFF, 0xFF,
                        0x00, 0x05, 0xFE, 0x02, 0xFE, 0xA2, 0x36, 0xA1,
                        0xD4, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E,
                        0x44, 0xAE, 0x42, 0x60, 0x82
                    };
                    entryStream.Write(pngData, 0, pngData.Length);
                }
                files.Add(filePath);
            }
            return files;
        }
    }
}