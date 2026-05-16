using System;
using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Xunit;
using Xunit.Abstractions;

namespace Test.Performance
{
    /// <summary>
    /// Isolate EXACTLY what causes PerformanceMetricsService overhead
    /// </summary>
    public class PerformanceMetricsServiceDiagnostic
    {
        private readonly ITestOutputHelper _output;

        public PerformanceMetricsServiceDiagnostic(ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public async Task DiagnoseExactOverheadSource()
        {
            _output.WriteLine("\n========== OVERHEAD DIAGNOSTIC ==========\n");

            // Test 1: Create logger
            _output.WriteLine("--- Test 1: Logger Creation ---");
            var sw1 = Stopwatch.StartNew();
            var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Warning));
            var logger = loggerFactory.CreateLogger<MangaReaderAPI.Services.PerformanceMetricsService>();
            sw1.Stop();
            _output.WriteLine($"Logger creation: {sw1.ElapsedMilliseconds}ms\n");

            // Test 2: Constructor (includes Timer creation)
            _output.WriteLine("--- Test 2: PerformanceMetricsService Constructor ---");
            var sw2 = Stopwatch.StartNew();
            var metricsService = new MangaReaderAPI.Services.PerformanceMetricsService(logger);
            sw2.Stop();
            _output.WriteLine($"Constructor (with Timer): {sw2.ElapsedMilliseconds}ms\n");

            // Test 3: First MeasureOperation call
            _output.WriteLine("--- Test 3: First MeasureOperation Call ---");
            var sw3 = Stopwatch.StartNew();
            var disposable = metricsService.MeasureOperation("Test1");
            sw3.Stop();
            _output.WriteLine($"First MeasureOperation: {sw3.ElapsedMilliseconds}ms\n");

            // Test 4: Work simulation + dispose
            _output.WriteLine("--- Test 4: Simulated Work + Dispose ---");
            var sw4 = Stopwatch.StartNew();
            await Task.Delay(10); // Simulate 10ms work
            disposable.Dispose();
            sw4.Stop();
            _output.WriteLine($"Work + Dispose: {sw4.ElapsedMilliseconds}ms\n");

            // Test 5: Second MeasureOperation (cached paths)
            _output.WriteLine("--- Test 5: Second MeasureOperation ---");
            var sw5 = Stopwatch.StartNew();
            using (metricsService.MeasureOperation("Test2"))
            {
                await Task.Delay(10);
            }
            sw5.Stop();
            _output.WriteLine($"Second operation: {sw5.ElapsedMilliseconds}ms\n");

            // Test 6: Bare stopwatch for comparison
            _output.WriteLine("--- Test 6: Bare Stopwatch (control) ---");
            var sw6 = Stopwatch.StartNew();
            await Task.Delay(10);
            sw6.Stop();
            _output.WriteLine($"Just stopwatch: {sw6.ElapsedMilliseconds}ms\n");

            // Test 7: Using block overhead
            _output.WriteLine("--- Test 7: Full using() Block ---");
            var outer = Stopwatch.StartNew();
            using (var timer = metricsService.MeasureOperation("FullTest"))
            {
                await Task.Delay(10);
            }
            outer.Stop();
            var recorded = metricsService.GetMetric("FullTest");
            _output.WriteLine($"Outer measurement: {outer.ElapsedMilliseconds}ms");
            _output.WriteLine($"Recorded metric:   {recorded}ms");
            _output.WriteLine($"Overhead:         {outer.ElapsedMilliseconds - recorded}ms\n");

            _output.WriteLine("========================================");
        }
    }
}