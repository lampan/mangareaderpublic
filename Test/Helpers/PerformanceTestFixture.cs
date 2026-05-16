using System;
using System.Threading.Tasks;
using MangaReaderAPI.Services.Interfaces;
using Xunit;
using Xunit.Abstractions;

namespace Test.Helpers
{
    /// <summary>
    /// Simplified test fixture that no longer tracks performance metrics
    /// </summary>
    public class PerformanceTestFixture : IAsyncLifetime
    {
        /// <summary>
        /// Creates a new instance of PerformanceTestFixture
        /// </summary>
        public PerformanceTestFixture(
            string testName,
            ITestOutputHelper? output = null,
            bool saveReports = false,
            string reportsDirectory = "TestReports")
        {
            // No-op constructor
        }

        /// <summary>
        /// Initialize the test fixture
        /// </summary>
        public Task InitializeAsync()
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Clean up the test fixture
        /// </summary>
        public Task DisposeAsync()
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Simplified method that no longer measures performance
        /// </summary>
        public void Measure(string operationName, Action action)
        {
            action();
        }

        /// <summary>
        /// Simplified method that no longer measures performance
        /// </summary>
        public async Task MeasureAsync(string operationName, Func<Task> action)
        {
            await action();
        }

        /// <summary>
        /// Simplified method that no longer measures performance
        /// </summary>
        public async Task<T> MeasureAsync<T>(string operationName, Func<Task<T>> func)
        {
            return await func();
        }
    }
}