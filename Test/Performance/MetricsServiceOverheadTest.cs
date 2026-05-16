using System;
using System.Diagnostics;
using System.IO;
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
    [Trait("Category", "Performance")]
    public class MetricsServiceOverheadTest : IntegrationTestBase
    {
        public MetricsServiceOverheadTest(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture)
            : base(output, containerFixture)
        {
        }

        [Fact]
        public async Task ComparePerformanceMetricsServiceVsDirectStopwatch()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"metrics_overhead_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                // Create 2 identical test files
                var file1 = CreateTestFile(tempDir, "file1.cbz");
                var file2 = CreateTestFile(tempDir, "file2.cbz");

                Output.WriteLine("\n========== FAIR COMPARISON: SAME DB STATE ==========\n");

                // Test 1: PerformanceMetricsService (with fresh DB)
                Output.WriteLine("--- Method 1: PerformanceMetricsService ---");
                await ContainerFixture.CleanDatabaseAsync(DbContext!);

                var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
                var logger = loggerFactory.CreateLogger<MangaReaderAPI.Services.PerformanceMetricsService>();
                var metricsService = new MangaReaderAPI.Services.PerformanceMetricsService(logger);

                using var scope1 = Factory!.Services.CreateScope();
                var fileScanner1 = scope1.ServiceProvider.GetRequiredService<IMangaFileScanner>();

                using (metricsService.MeasureOperation("Test"))
                {
                    await fileScanner1.ProcessMangaFileAsync(file1);
                }

                var metricsTime = metricsService.GetMetric("Test");
                Output.WriteLine($"Time: {metricsTime}ms\n");

                // Test 2: Direct Stopwatch (with fresh DB - identical conditions)
                Output.WriteLine("--- Method 2: Direct Stopwatch ---");
                await ContainerFixture.CleanDatabaseAsync(DbContext!);

                using var scope2 = Factory!.Services.CreateScope();
                var fileScanner2 = scope2.ServiceProvider.GetRequiredService<IMangaFileScanner>();

                var sw = Stopwatch.StartNew();
                await fileScanner2.ProcessMangaFileAsync(file2);
                sw.Stop();

                Output.WriteLine($"Time: {sw.ElapsedMilliseconds}ms\n");

                // Analysis
                Output.WriteLine("========== ANALYSIS ==========");
                Output.WriteLine($"PerformanceMetricsService: {metricsTime}ms");
                Output.WriteLine($"Direct Stopwatch:          {sw.ElapsedMilliseconds}ms");
                Output.WriteLine($"Difference:                {Math.Abs(metricsTime - sw.ElapsedMilliseconds)}ms");

                var avgTime = (metricsTime + sw.ElapsedMilliseconds) / 2.0;
                var percentDiff = avgTime > 0
                    ? Math.Abs((metricsTime - sw.ElapsedMilliseconds) / avgTime * 100)
                    : 0;

                Output.WriteLine($"Percent difference:        {percentDiff:F1}%\n");

                if (percentDiff < 15)
                {
                    Output.WriteLine("✓ CONCLUSION: No significant overhead");
                    Output.WriteLine("  Both methods are equivalent for performance testing.");
                    Output.WriteLine("  PerformanceMetricsService is safe to use.");
                }
                else
                {
                    Output.WriteLine("⚠ CONCLUSION: Significant difference detected!");
                    if (metricsTime > sw.ElapsedMilliseconds)
                    {
                        Output.WriteLine("  PerformanceMetricsService appears slower.");
                        Output.WriteLine("  Recommend using direct Stopwatch for tests.");
                    }
                    else
                    {
                        Output.WriteLine("  Unusual: PerformanceMetricsService faster (test variance?).");
                    }
                }

                Output.WriteLine("====================================\n");
            }
            finally
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
        }

        private string CreateTestFile(string directory, string filename)
        {
            var filePath = Path.Combine(directory, filename);

            using (var zipStream = new FileStream(filePath, FileMode.Create))
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("page_001.png");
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

            return filePath;
        }
    }
}