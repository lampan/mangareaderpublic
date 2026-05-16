using System;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Xunit.Abstractions;

namespace Test.Helpers
{
    public static class TestLoggingHelper
    {
        public static void ConfigureLogging(IServiceCollection services)
        {
            // Configure Serilog
            var serilogLogger = new LoggerConfiguration()
                .MinimumLevel.Warning()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Fatal)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .MinimumLevel.Override("MangaReaderAPI", LogEventLevel.Warning)
                .WriteTo.Console(restrictedToMinimumLevel: LogEventLevel.Warning)
                .CreateLogger();

            // Add Serilog to the service collection
            services.AddLogging(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(LogLevel.Warning);
                builder.AddSerilog(serilogLogger, dispose: true);
            });
        }

        /// <summary>
        /// Configure logging with XUnit test output
        /// </summary>
        /// <param name="services">The service collection</param>
        /// <param name="testOutput">The test output helper</param>
        /// <param name="minLevel">The minimum log level</param>
        public static void ConfigureXUnitLogging(IServiceCollection services, ITestOutputHelper testOutput, LogLevel minLevel = LogLevel.Debug)
        {
            services.AddLogging(builder =>
            {
                builder.ClearProviders();
                builder.SetMinimumLevel(minLevel);
                builder.AddProvider(new XUnitLoggerProvider(testOutput));
            });
        }

        public static ILoggerFactory CreateMinimalLoggerFactory()
        {
            return LoggerFactory.Create(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Warning)
                    .AddFilter("Microsoft", LogLevel.Warning)
                    .AddFilter("Microsoft.EntityFrameworkCore", LogLevel.Warning)
                    .AddFilter("Microsoft.EntityFrameworkCore.Database.Command", LogLevel.None)
                    .AddFilter("MangaReaderAPI", LogLevel.Warning)
                    .AddConsole();
            });
        }

        /// <summary>
        /// Configure Serilog to write to XUnit test output
        /// </summary>
        /// <param name="testOutput">The test output helper</param>
        /// <param name="minLevel">The minimum log level</param>
        /// <returns>The configured logger</returns>
        public static Serilog.Core.Logger CreateXUnitSerilogLogger(ITestOutputHelper testOutput, LogEventLevel minLevel = LogEventLevel.Debug)
        {
            return new LoggerConfiguration()
                .MinimumLevel.Is(minLevel)
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Fatal)
                .WriteTo.TestOutput(testOutput)
                .CreateLogger();
        }
    }
}