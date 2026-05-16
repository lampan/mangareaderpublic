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
    public class FactoryInitializationTest(ITestOutputHelper output, PostgreSqlContainerFixture containerFixture) : IntegrationTestBase(output, containerFixture)
    {
        [Fact]
        public async Task MeasureFactoryAccessOverheadAsync()
        {
            var tempDir = Path.Combine(Path.GetTempPath(), $"factory_test_{Guid.NewGuid()}");
            Directory.CreateDirectory(tempDir);

            try
            {
                var file = CreateTestFile(tempDir, "test.cbz");

                Output.WriteLine("\n========== FACTORY INITIALIZATION TEST ==========\n");

                // Clean DB to ensure cold-start
                await ContainerFixture.CleanDatabaseAsync(DbContext!);

                // Measure 1: Factory.Services.GetRequiredService
                Output.WriteLine("--- Measurement 1: Factory Access Time ---");
                var sw1 = Stopwatch.StartNew();
                var loggerFactory = Factory!.Services.GetRequiredService<ILoggerFactory>();
                sw1.Stop();
                Output.WriteLine($"Factory!.Services.GetRequiredService<ILoggerFactory>(): {sw1.ElapsedMilliseconds}ms\n");

                // Measure 2: Create PerformanceMetricsService
                Output.WriteLine("--- Measurement 2: Create PerformanceMetricsService ---");
                var sw2 = Stopwatch.StartNew();
                var logger = loggerFactory.CreateLogger<MangaReaderAPI.Services.PerformanceMetricsService>();
                var metricsService = new MangaReaderAPI.Services.PerformanceMetricsService(logger);
                sw2.Stop();
                Output.WriteLine($"Logger + PerformanceMetricsService creation: {sw2.ElapsedMilliseconds}ms\n");

                // Measure 3: Get file scanner
                Output.WriteLine("--- Measurement 3: Get FileScanner ---");
                var sw3 = Stopwatch.StartNew();
                using var scope = Factory!.Services.CreateScope();
                var fileScanner = scope.ServiceProvider.GetRequiredService<IMangaFileScanner>();
                sw3.Stop();
                Output.WriteLine($"CreateScope + GetRequiredService<IMangaFileScanner>: {sw3.ElapsedMilliseconds}ms\n");

                // Measure 4: Actual file processing
                Output.WriteLine("--- Measurement 4: File Processing ---");
                var sw4 = Stopwatch.StartNew();
                await fileScanner.ProcessMangaFileAsync(file);
                sw4.Stop();
                Output.WriteLine($"ProcessMangaFileAsync: {sw4.ElapsedMilliseconds}ms\n");

                // Measure 5: Using PerformanceMetricsService wrapper
                Output.WriteLine("--- Measurement 5: With PerformanceMetricsService Wrapper ---");
                await ContainerFixture.CleanDatabaseAsync(DbContext!);

                using var scope2 = Factory!.Services.CreateScope();
                var fileScanner2 = scope2.ServiceProvider.GetRequiredService<IMangaFileScanner>();

                var sw5 = Stopwatch.StartNew();
                long recordedTime;
                using (metricsService.MeasureOperation("Test"))
                {
                    await fileScanner2.ProcessMangaFileAsync(file);
                }
                recordedTime = metricsService.GetMetric("Test");
                sw5.Stop();

                Output.WriteLine($"Outer stopwatch: {sw5.ElapsedMilliseconds}ms");
                Output.WriteLine($"Recorded metric: {recordedTime}ms");
                Output.WriteLine($"Wrapper overhead: {sw5.ElapsedMilliseconds - recordedTime}ms\n");

                Output.WriteLine("========== ANALYSIS ==========");
                Output.WriteLine($"Factory access:        {sw1.ElapsedMilliseconds}ms");
                Output.WriteLine($"Metrics service setup: {sw2.ElapsedMilliseconds}ms");
                Output.WriteLine($"Get file scanner:      {sw3.ElapsedMilliseconds}ms");
                Output.WriteLine($"Actual processing:     {sw4.ElapsedMilliseconds}ms");
                Output.WriteLine($"Metrics wrapper:       {sw5.ElapsedMilliseconds - recordedTime}ms");
                Output.WriteLine("\nCONCLUSION:");

                var setupTime = sw1.ElapsedMilliseconds + sw2.ElapsedMilliseconds + sw3.ElapsedMilliseconds;
                Output.WriteLine($"Total setup overhead:  {setupTime}ms");
                Output.WriteLine($"Actual work:           {sw4.ElapsedMilliseconds}ms");

                if (sw1.ElapsedMilliseconds > 100)
                {
                    Output.WriteLine("\n⚠ Factory access is SLOW (>100ms)!");
                    Output.WriteLine("  This is the source of the overhead, NOT PerformanceMetricsService.");
                }
                else if (sw3.ElapsedMilliseconds > 50)
                {
                    Output.WriteLine("\n⚠ GetFileScanner is slow (>50ms)!");
                    Output.WriteLine("  Scope/DI resolution overhead detected.");
                }
                else
                {
                    Output.WriteLine("\n✓ No significant overhead from Factory or PerformanceMetricsService");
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

        private static string CreateTestFile(string directory, string filename)
        {
            var filePath = Path.Combine(directory, filename);

            using (var zipStream = new FileStream(filePath, FileMode.Create))
            using (var archive = new System.IO.Compression.ZipArchive(zipStream, System.IO.Compression.ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("page_001.png");
                using var entryStream = entry.Open();
                byte[] pngData = [
                    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
                    0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
                    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
                    0x08, 0x02, 0x00, 0x00, 0x00, 0x90, 0x77, 0x53,
                    0xDE, 0x00, 0x00, 0x00, 0x0C, 0x49, 0x44, 0x41,
                    0x54, 0x08, 0xD7, 0x63, 0xF8, 0xFF, 0xFF, 0xFF,
                    0x00, 0x05, 0xFE, 0x02, 0xFE, 0xA2, 0x36, 0xA1,
                    0xD4, 0x00, 0x00, 0x00, 0x00, 0x49, 0x45, 0x4E,
                    0x44, 0xAE, 0x42, 0x60, 0x82
                ];
                entryStream.Write(pngData, 0, pngData.Length);
            }

            return filePath;
        }
    }
}