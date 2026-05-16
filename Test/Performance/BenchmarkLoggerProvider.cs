using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Test.Performance
{
    public class BenchmarkLoggerProvider : ILoggerProvider
    {
        private readonly ITestOutputHelper _testOutputHelper;
        private readonly Dictionary<string, BenchmarkLogger> _loggers = new Dictionary<string, BenchmarkLogger>();

        public BenchmarkLoggerProvider(ITestOutputHelper testOutputHelper)
        {
            _testOutputHelper = testOutputHelper;
        }

        public ILogger CreateLogger(string categoryName)
        {
            if (!_loggers.TryGetValue(categoryName, out var logger))
            {
                logger = new BenchmarkLogger(_testOutputHelper, categoryName);
                _loggers.Add(categoryName, logger);
            }

            return logger;
        }

        public void Dispose()
        {
            _loggers.Clear();
        }

        private class BenchmarkLogger : ILogger
        {
            private readonly ITestOutputHelper _testOutputHelper;
            private readonly string _categoryName;

            public BenchmarkLogger(ITestOutputHelper testOutputHelper, string categoryName)
            {
                _testOutputHelper = testOutputHelper;
                _categoryName = categoryName;
            }

            public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel,
                EventId eventId,
                TState state,
                Exception? exception,
                Func<TState, Exception?, string> formatter)
            {
                try
                {
                    var message = formatter(state, exception);
                    var logLevelString = GetLogLevelString(logLevel);
                    _testOutputHelper.WriteLine($"[{logLevelString}] {_categoryName}: {message}");

                    if (exception != null)
                    {
                        _testOutputHelper.WriteLine($"Exception: {exception}");
                    }
                }
                catch
                {
                    // Ignore errors when writing to test output
                }
            }

            private static string GetLogLevelString(LogLevel logLevel)
            {
                return logLevel switch
                {
                    LogLevel.Trace => "TRACE",
                    LogLevel.Debug => "DEBUG",
                    LogLevel.Information => "INFO",
                    LogLevel.Warning => "WARN",
                    LogLevel.Error => "ERROR",
                    LogLevel.Critical => "CRIT",
                    _ => logLevel.ToString()
                };
            }
        }

        private class NullScope : IDisposable
        {
            public static NullScope Instance { get; } = new NullScope();

            private NullScope() { }

            public void Dispose() { }
        }
    }
}