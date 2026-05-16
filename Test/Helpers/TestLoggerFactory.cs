using System;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace Test.Helpers
{
    /// <summary>
    /// Simplified factory for creating loggers for tests
    /// </summary>
    public static class TestLoggerFactory
    {
        /// <summary>
        /// Create a logger factory that logs to the test output
        /// </summary>
        /// <param name="output">Test output helper</param>
        /// <param name="minLevel">Minimum log level</param>
        /// <returns>Logger factory</returns>
        public static ILoggerFactory CreateTestLoggerFactory(ITestOutputHelper output, LogLevel minLevel = LogLevel.Debug)
        {
            var factory = new LoggerFactory();
            factory.AddProvider(new XUnitLoggerProvider(output));
            return factory;
        }

        /// <summary>
        /// Create a logger for a specific category
        /// </summary>
        /// <typeparam name="T">Category type</typeparam>
        /// <param name="output">Test output helper</param>
        /// <param name="minLevel">Minimum log level</param>
        /// <returns>Logger</returns>
        public static ILogger<T> CreateLogger<T>(ITestOutputHelper output, LogLevel minLevel = LogLevel.Debug)
        {
            return CreateTestLoggerFactory(output, minLevel).CreateLogger<T>();
        }
    }

    /// <summary>
    /// XUnit logger provider for tests
    /// </summary>
    public class XUnitLoggerProvider : ILoggerProvider
    {
        private readonly ITestOutputHelper _testOutputHelper;

        public XUnitLoggerProvider(ITestOutputHelper testOutputHelper)
        {
            _testOutputHelper = testOutputHelper;
        }

        public ILogger CreateLogger(string categoryName)
        {
            return new XUnitLogger(_testOutputHelper, categoryName);
        }

        public void Dispose()
        {
            // No resources to dispose
        }
    }

    /// <summary>
    /// XUnit logger implementation
    /// </summary>
    public class XUnitLogger : ILogger
    {
        private readonly ITestOutputHelper _testOutputHelper;
        private readonly string _categoryName;

        public XUnitLogger(ITestOutputHelper testOutputHelper, string categoryName)
        {
            _testOutputHelper = testOutputHelper;
            _categoryName = categoryName;
        }

        public IDisposable BeginScope<TState>(TState state) where TState : notnull
        {
            return NullScope.Instance;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            try
            {
                _testOutputHelper.WriteLine($"{logLevel} [{_categoryName}] {formatter(state, exception)}");
                if (exception != null)
                {
                    // Log the exception with more details
                    _testOutputHelper.WriteLine("--- EXCEPTION DETAILS ---");
                    _testOutputHelper.WriteLine($"Exception Type: {exception.GetType().FullName}");
                    _testOutputHelper.WriteLine($"Message: {exception.Message}");
                    _testOutputHelper.WriteLine($"Source: {exception.Source}");

                    // Log stack trace with better formatting
                    _testOutputHelper.WriteLine("Stack Trace:");
                    var stackLines = exception.StackTrace?.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
                    if (stackLines != null)
                    {
                        foreach (var line in stackLines)
                        {
                            _testOutputHelper.WriteLine($"  {line.Trim()}");
                        }
                    }

                    // Log inner exception if present
                    var innerException = exception.InnerException;
                    if (innerException != null)
                    {
                        _testOutputHelper.WriteLine("--- INNER EXCEPTION ---");
                        _testOutputHelper.WriteLine($"Type: {innerException.GetType().FullName}");
                        _testOutputHelper.WriteLine($"Message: {innerException.Message}");
                        _testOutputHelper.WriteLine($"Source: {innerException.Source}");

                        // Log inner exception stack trace
                        _testOutputHelper.WriteLine("Stack Trace:");
                        var innerStackLines = innerException.StackTrace?.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
                        if (innerStackLines != null)
                        {
                            foreach (var line in innerStackLines)
                            {
                                _testOutputHelper.WriteLine($"  {line.Trim()}");
                            }
                        }
                    }

                    _testOutputHelper.WriteLine("------------------------");
                }
            }
            catch (InvalidOperationException)
            {
                // Test output helper might be disposed if the test has completed
            }
        }
    }

    /// <summary>
    /// Null scope implementation for the logger
    /// </summary>
    public class NullScope : IDisposable
    {
        public static NullScope Instance { get; } = new NullScope();

        private NullScope()
        {
        }

        public void Dispose()
        {
        }
    }
}