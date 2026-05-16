using System.Collections.Concurrent;
using System.Reflection;
using MangaReaderAPI.Services;
using MangaReaderAPI.Services.Interfaces;
using Microsoft.Extensions.Logging;
using Moq;

namespace Test.Services
{
    public class PerformanceMetricsServiceTests
    {
        [Fact]
        public async Task RecordMetric_WhenCalledConcurrently_ShouldRemainThreadSafeAndBoundHistory()
        {
            // Arrange
            var logger = new Mock<ILogger<PerformanceMetricsService>>();
            var config = new Mock<ISystemConfigService>();
            config.Setup(c => c.GetValue("Performance.MetricsHistoryLimit", 100)).Returns(10);
            config.Setup(c => c.GetValue("Performance.ReportingIntervalMinutes", 5)).Returns(60);

            using var service = new PerformanceMetricsService(logger.Object, config.Object);
            const string metric = "ConcurrentMetric";
            const int iterations = 1000;

            // Act
            await Task.WhenAll(Enumerable.Range(1, iterations)
                .Select(i => Task.Run(() => service.RecordMetric(metric, i))));

            // Assert
            var stats = service.GetAllStatistics();
            Assert.True(stats.ContainsKey(metric));
            Assert.Equal(iterations, stats[metric].Count);
            Assert.Equal(1, stats[metric].MinTime);
            Assert.Equal(iterations, stats[metric].MaxTime);

            var historyStoreField = typeof(PerformanceMetricsService)
                .GetField("_metricHistory", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(historyStoreField);

            var historyStore = (ConcurrentDictionary<string, ConcurrentQueue<long>>)historyStoreField!.GetValue(service)!;
            Assert.True(historyStore.ContainsKey(metric));
            Assert.True(historyStore[metric].Count <= 10);
        }
    }
}
