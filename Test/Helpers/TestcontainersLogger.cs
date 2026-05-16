using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using DotNet.Testcontainers.Configurations;
using DotNet.Testcontainers.Containers;
using Microsoft.Extensions.Logging;
using Testcontainers.PostgreSql;

namespace Test.Helpers
{
    /// <summary>
    /// Custom logging provider for testcontainers to filter logs
    /// </summary>
    public class TestcontainersLogger : ILogger
    {
        private readonly LogLevel _minLogLevel;
        private readonly string _categoryName;

        /// <summary>
        /// Creates a new instance of TestcontainersLogger
        /// </summary>
        /// <param name="categoryName">The category name for the logger</param>
        /// <param name="minLogLevel">The minimum log level to display</param>
        public TestcontainersLogger(string categoryName, LogLevel minLogLevel)
        {
            _categoryName = categoryName;
            _minLogLevel = minLogLevel;
        }

        /// <inheritdoc />
        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => logLevel >= _minLogLevel;

        /// <inheritdoc />
        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            // Only log if it's at or above the minimum log level
            if (logLevel >= _minLogLevel)
            {
                // Format the log message with a prefix to identify it as a testcontainers log
                Console.WriteLine($"[testcontainers:{_categoryName}] {formatter(state, exception)}");
            }
        }

        private class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new NullScope();

            private NullScope() { }

            public void Dispose() { }
        }
    }

    /// <summary>
    /// Factory for creating testcontainers loggers
    /// </summary>
    public class TestcontainersLoggerProvider : ILoggerProvider
    {
        private readonly LogLevel _minLogLevel;

        /// <summary>
        /// Creates a new instance of TestcontainersLoggerProvider
        /// </summary>
        /// <param name="minLogLevel">The minimum log level to display</param>
        public TestcontainersLoggerProvider(LogLevel minLogLevel)
        {
            _minLogLevel = minLogLevel;
        }

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName)
        {
            return new TestcontainersLogger(categoryName, _minLogLevel);
        }

        /// <inheritdoc />
        public void Dispose()
        {
            // No resources to dispose
        }
    }

    /// <summary>
    /// Simplified log consumer for Testcontainers
    /// </summary>
    public class TestcontainersLogConsumer : IOutputConsumer
    {
        private readonly MemoryStream _stdoutStream = new MemoryStream();
        private readonly MemoryStream _stderrStream = new MemoryStream();
        private bool _enabled = true;

        /// <summary>
        /// Creates a new instance of TestcontainersLogConsumer
        /// </summary>
        /// <param name="minLogLevel">The minimum log level to display</param>
        public TestcontainersLogConsumer(LogLevel minLogLevel)
        {
            // No-op constructor
        }

        /// <inheritdoc />
        public bool Enabled => _enabled;

        /// <inheritdoc />
        public Stream Stdout => _stdoutStream;

        /// <inheritdoc />
        public Stream Stderr => _stderrStream;

        /// <inheritdoc />
        public void Dispose()
        {
            _stdoutStream.Dispose();
            _stderrStream.Dispose();
        }

        /// <inheritdoc />
        public void StartCapture()
        {
            _enabled = true;
        }

        /// <inheritdoc />
        public void StopCapture()
        {
            _enabled = false;
        }

        /// <inheritdoc />
        public void Collect(string stdout, string stderr)
        {
            // No-op implementation
        }
    }
}